// MODIFIED for Never60Hz, 2026-12-21: removed the BlackShark V3 / V3 Pro, BlackShark V2 Pro
// (2023) and Barracuda X (2022) readers, because they send more than battery queries (remote-mode switch or
// handshake). Notes on those models below are kept for reference. Cached readings now carry readTick.
//
// Razer BlackShark headsets with their own vendor protocol (not the 90-byte Razer feature report).
//
// BlackShark V3 / V3 Pro (1532:0576/0577 V3 Pro, 0579/057A V3, 0A4E/0A55 V3 Pro for Xbox,
// 101B V3 Pro for PlayStation receiver), interface 5;
// V3 X further down.
// 64-byte output report 02: [02][00][60][00 00][00][size][00 00][dir][class][sub][argc][args]..
// [62] = XOR of bytes 0..61. GET battery = class 21 -> reply args [level %][charging].
// The headset drops its 2.4 GHz link if the battery is queried every few seconds, so it is asked at
// most once every 5 minutes and the last reading is reused in between.
// Protocol from OpenRazer PR #2794 (docs/v3_pro_protocol.md) and github.com/ReedME/omarchy-blackshark-v3.
//
// BlackShark V2 Pro (2020), receiver 1532:0528, and Barracuda X (2021), receiver 1532:0536,
// use the same Avnera battery query via 64-byte feature report FF on interface 3, FF00:0001.
// The Barracuda X reply header, voltage and percentage were confirmed on its 2.4 GHz receiver.
// Request from https://github.com/openrazer/openrazer/issues/1280#issuecomment-1094116217.
// Reply and power states documented in https://github.com/HeyOkay/HaloBattery/blob/main/providers/blackshark2020.py.
//
// BlackShark V2 Pro (2023), HyperSpeed dongle 1532:0555, vendor collection (usage page FF00).
// 64-byte output report 02, "PA" envelope: [02][80][8+len][00 00]['P']['A'][08][00][type][cmd][flag][len].
// Remote mode on/off = [02][80][07][00 00]['P']['A'][0E][00][02][E1][1/0]; Synapse asserts it around
// every query, and the first frame after ~0.3 s idle only wakes the link, so one extra remote-on is
// sent first. Query type 03: cmd 21 = battery 0-100, cmd 2A = charging (0 = on battery).
// Reply: [02].. [12]=cmd echo [13]=01 ACK [14]=len [15..]=data.
// Protocol from OpenRazer PR #2862 (driver/razerblackshark_driver.c, from a capture of 1532:0555)
// and HaloBattery providers/blackshark.py.
//
// Barracuda X (2022), YS-Tech 2.4 GHz receiver 1532:0550, vendor collection FF00:0001, report id 02.
// The receiver bridges USB HID to the headset's Airoha chip. Output report (64 bytes):
// [02][80][len][crc lo][crc hi][payload..], crc = CRC-16/XMODEM over the whole report with the crc bytes zero.
// After each write the bridge answers a GetInputReport(02) with [02]['O'] (taken) or [02]['F'] (busy).
// Input reports are [02][len][stream..]; the stream carries frames [50 49][group][..][len lo][len hi]..
// (10-byte header, payload length in bytes 8-9). Airoha command = [50 41][group][seq][body..].
// Remote mode (group 0E, body 02 E1 01/00) makes the receiver forward commands to the headset; it is switched
// on for one query and off again afterwards, like the BlackShark V2 Pro. The headset does not answer when it
// is off, out of range or in Bluetooth mode. Customer data GET (group 08, body 03 <cmd> 00 00), reply op 01:
// cmd 21 = battery 0-100, cmd 2A = cable (00 / 01).
// Query rounds are rate-limited by razer_barracuda_gate.h (headset going mute until replugged, see there).
// Protocol from github.com/mehdibouchami/razer-barracuda-x-battery (YS-Tech framing) and
// github.com/nightdevx/barracuda-x-battery (checked on a 1532:0550 receiver).
// 1532:054E uses the same collection and protocol, verified on real hardware.
//
// The later receiver revision 1532:0552 ("Barracuda X 2.4", vendor collection FF00:0000) has a Macronix bridge
// with report id 01 and no CRC or 'O' / 'F' acknowledgement. It is put in app mode first: [01 40] -> [01 40 01 01].
// Output report [01][80][len][payload..], input reports [01][80][len][stream..]; the Airoha commands and frames
// inside are the same as on 0550. Framing from github.com/KhromotozzDevOut/razer-barracuda-battery-tray and
// issue #277.
#include "drivers.h"

#include <algorithm>
#include <iterator>
#include <map>

namespace {

constexpr ULONGLONG kMinIntervalMs = 5 * 60 * 1000;

struct Cached { ULONGLONG at = 0; DeviceStatus status; bool valid = false; };
std::map<USHORT, Cached> g_cache;

// ---- BlackShark V2 HyperSpeed: MediaTek vendor HID (NOT V2 Pro PA protocol) ----------------------
// Based on justik13/razer-blackshark-v2-hyperspeed-webhid (MIT).
// Dongle 1532:0565, vendor collection usage page FF14 (FF00 fallback), usually interface 3.
// HID report: [02][00][60|seq][00 00 00][04][00][00][80][cmd][00][00]...[xor][00].
// Only GET 0x21 (battery) and GET 0x2A (charging) are issued; no settings are modified.

BYTE NextHsSeq() {
    static BYTE seq = 0;
    return static_cast<BYTE>(0x60 | ((seq++) & 0x1F));
}

std::vector<BYTE> HsQueryFrame(BYTE cmd, BYTE seq) {
    std::vector<BYTE> b(64, 0);
    b[0] = 0x02; // report ID, excluded from WebHID payload, included in Win32 Write
    b[2] = seq;
    b[6] = 0x04; // GET request length
    b[9] = 0x80; // route from RF dongle to headset
    b[10] = cmd;
    BYTE checksum = 0;
    for (int i = 0; i < 62; ++i) checksum ^= b[i];
    b[62] = checksum;
    return b;
}

// The Win32 HID layer returns the report ID in r[0] for numbered reports.
// WebHID's payload offsets are therefore shifted by one here.
bool ParseHsReply(const std::vector<BYTE>& r, BYTE cmd, BYTE seq, int& value, bool chroma = false) {
    if (r.size() < 64 || r[0] != 0x02 || r[2] != seq || r[10] != cmd || r[12] < 1) return false;
    BYTE checksum = 0;
    for (int i = 1; i < 62; ++i) checksum ^= r[i];
    if (checksum != r[62]) return false;
    // Chroma uses the fixed 0x60 transaction ID. Check the whole reply header to
    // reject stale events, receiver replies and error status (no headset online).
    if (chroma && (r[1] != 0x02 || r[3] != 0 || r[4] != 0 || r[5] != 0 ||
                   r[6] != 0x05 || r[7] != 0 || r[8] != 0x80 || r[9] != 0x80 ||
                   r[11] != 0x01 || r[12] != 0x01)) return false;
    value = r[13];
    return true;
}

int HsQuery(HidDev& d, BYTE cmd, bool chroma = false) {
    const BYTE seq = chroma ? 0x60 : NextHsSeq();
    d.Flush();
    if (!d.Write(HsQueryFrame(cmd, seq))) return -1;
    const ULONGLONG end = GetTickCount64() + 650;
    std::vector<BYTE> r;
    while (GetTickCount64() < end) {
        int remaining = static_cast<int>(end - GetTickCount64());
        if (d.Read(r, remaining) < 0) break;
        int value = -1;
        if (ParseHsReply(r, cmd, seq, value, chroma)) return value;
    }
    return -1;
}

void PollBlackSharkV2HyperSpeed(PollContext& ctx) {
    constexpr USHORT pid = 0x0565; // 2.4 GHz dongle, not the wired 056E variant
    if (ctx.IsClaimed(0x1532, pid)) return;
    auto colls = ctx.Find(0x1532, pid, [](const HidColl& c) {
        return (c.page() == 0xFF14 || c.page() == 0xFF00) &&
               c.usage() == 0x01 && c.outLen() >= 64 && c.inLen() >= 64;
    });
    // Prefer the specific vendor control interface so audio/telephony endpoints are not touched.
    for (const HidColl* c : colls) {
        if (c->page() != 0xFF14) continue;
        HidDev d;
        if (!d.Open(*c)) continue;
        const int level = HsQuery(d, 0x21);
        if (level < 0 || level > 100) continue;
        const int charging = HsQuery(d, 0x2A);
        DeviceStatus s;
        s.key = L"blackshark:" + Hex4(pid);
        s.name = L"Razer BlackShark V2 HyperSpeed";
        s.kind = DeviceKind::Headset;
        s.via = L"2.4 GHz receiver";
        s.percent = level;
        s.charging = charging > 0;
        ctx.Add(s, 0x1532, pid);
        return;
    }
    // Fallback for firmware exposing the control collection on FF00.
    for (const HidColl* c : colls) {
        if (c->page() != 0xFF00) continue;
        HidDev d;
        if (!d.Open(*c)) continue;
        const int level = HsQuery(d, 0x21);
        if (level < 0 || level > 100) continue;
        const int charging = HsQuery(d, 0x2A);
        DeviceStatus s;
        s.key = L"blackshark:" + Hex4(pid);
        s.name = L"Razer BlackShark V2 HyperSpeed";
        s.kind = DeviceKind::Headset;
        s.via = L"2.4 GHz receiver";
        s.percent = level;
        s.charging = charging > 0;
        ctx.Add(s, 0x1532, pid);
        return;
    }
}

// Barracuda X Chroma (1532:0574): verified 0x60 / GET 21, 2A protocol.
// Device captures: tochtlani/synapseless PROTOCOL.md and itayavra/batterywatch#55.
// The receiver exposes FF14:0001 on interface 3. The headset does not answer when off.
void PollBarracudaXChroma(PollContext& ctx) {
    constexpr USHORT vid = 0x1532, pid = 0x0574;
    if (ctx.IsClaimed(vid, pid)) return;
    auto colls = ctx.Find(vid, pid, [](const HidColl& c) {
        return c.iface == 3 && c.page() == 0xFF14 && c.usage() == 0x0001 &&
               c.outLen() >= 64 && c.inLen() >= 64;
    });
    for (const HidColl* c : colls) {
        HidDev d;
        if (!d.Open(*c)) continue;
        const int level = HsQuery(d, 0x21, true);
        if (level < 0 || level > 100) continue;
        const int charge = HsQuery(d, 0x2A, true);
        DeviceStatus s;
        s.key = L"barracuda:" + Hex4(pid);
        s.name = L"Razer Barracuda X Chroma";
        s.kind = DeviceKind::Headset;
        s.via = L"2.4 GHz receiver";
        s.percent = level;
        s.charging = charge == 1;
        ctx.Add(s, vid, pid);
        return;
    }
}

void PollRazerAvneraHeadset(PollContext& ctx, USHORT pid, const wchar_t* name, const wchar_t* key, int iface = 3) {
    constexpr USHORT vid = 0x1532;
    constexpr int reportLen = 64, maxReads = 5;
    constexpr BYTE reply[] = { 0xFF, 0x0F, 0x05, 0xFE, 0x12, 0x04, 0x1F, 0x08, 0x05 };
    constexpr BYTE stale[] = { 0xFF, 0x01, 0x00, 0xFE, 0x12, 0x04, 0x1F, 0x08, 0x05 };
    if (ctx.IsClaimed(vid, pid)) return;
    auto colls = ctx.Find(vid, pid, [iface](const HidColl& c) {
        return c.iface == iface && c.page() == 0xFF00 && c.usage() == 0x0001 && c.featLen() == reportLen;
    });
    for (const HidColl* c : colls) {
        HidDev d;
        if (!d.OpenFeatureOnly(*c)) continue;
        if (!d.SetFeature({ 0xFF, 0x0A, 0x00, 0xFD, 0x04, 0x12, 0xF1, 0x02, 0x05 })) continue;

        std::vector<BYTE> r;
        for (int read = 0; read < maxReads; ++read) {
            Sleep(100);  // Synapse waits about 100 ms for the receiver to fetch headset status.
            if (!d.GetFeature(0xFF, r) || r.size() != reportLen) continue;
            const bool fresh = std::equal(std::begin(reply), std::end(reply), r.begin());
            // Give an in-flight request time to replace the old payload before reporting offline.
            const bool offline = read == maxReads - 1 && std::equal(std::begin(stale), std::end(stale), r.begin());
            if (!fresh && !offline) continue;

            DeviceStatus s;
            s.key = key;
            s.name = name;
            s.kind = DeviceKind::Headset;
            s.via = L"2.4 GHz receiver";
            s.millivolts = fresh ? (r[12] << 8) | r[13] : 0;
            s.connected = s.millivolts != 0;
            if (s.connected) {
                s.charging = r[11] == 0x09;
                s.full = r[11] == 0x06;  // charged (Nari power state, HaloBattery / BrimDeck)
                // A BlackShark receiver can jump to 80% as soon as charging starts, even from 10%.
                if (!s.charging && r[14] <= 100) s.percent = r[14];
            }
            ctx.Add(s, vid, pid);
            return;
        }
    }
}

// BlackShark V3 X (1532:057D HyperSpeed dongle, 057C cable): a different protocol on interface 0.
// 64-byte feature report 07: [07][status][txid][00 00 00][argc][class][cmd][args].. [62] = XOR of 3..60.
// Battery = class 07 cmd 80 -> args[1] is the level %; cmd 84 -> args[1] is charging.
// Status 02 = success, 01 = busy; anything else (e.g. headset off) is a failure.
// Protocol from OpenRazer PR #2899, verified on a 057D dongle.
bool V3xGet(HidDev& d, BYTE cmd, BYTE& value) {
    static BYTE txid = 0x40;
    for (int attempt = 0; attempt < 4; attempt++) {
        std::vector<BYTE> req(64, 0);
        req[0] = 0x07;
        req[2] = ++txid;
        req[6] = 0x02;
        req[7] = 0x07;
        req[8] = cmd;
        BYTE crc = 0;
        for (int i = 3; i <= 60; i++) crc ^= req[i];
        req[62] = crc;
        if (!d.SetFeature(req)) return false;
        Sleep(60);
        std::vector<BYTE> r;
        if (!d.GetFeature(0x07, r) || r.size() < 63) continue;
        if (r[2] != txid || r[7] != 0x07 || r[8] != cmd || r[6] < 2) continue;
        if (r[1] != 0x02 && r[1] != 0x01) return false;
        value = r[10];
        return true;
    }
    return false;
}

void PollBlackSharkV3X(PollContext& ctx) {
    for (USHORT pid : { (USHORT)0x057D, (USHORT)0x057C }) {
        if (ctx.IsClaimed(0x1532, pid)) continue;
        auto colls = ctx.Find(0x1532, pid, [](const HidColl& c) { return c.iface == 0 && c.featLen() >= 64; });
        if (colls.empty()) continue;
        Cached& cache = g_cache[pid];
        if (cache.valid && GetTickCount64() - cache.at < kMinIntervalMs) {
            ctx.Add(cache.status, 0x1532, pid);
            continue;
        }
        HidDev d;
        if (!d.OpenFeatureOnly(*colls[0])) continue;
        BYTE level = 0, charging = 0;
        if (!V3xGet(d, 0x80, level) || level > 100) continue;
        V3xGet(d, 0x84, charging);
        DeviceStatus s;
        s.key = L"blackshark:" + Hex4(pid);
        s.name = L"Razer BlackShark V3 X";
        s.kind = DeviceKind::Headset;
        s.via = pid == 0x057D ? L"2.4 GHz receiver" : L"USB cable";
        s.percent = level;
        s.charging = charging == 1;
        s.readTick = GetTickCount64();
        cache = { s.readTick, s, true };
        ctx.Add(s, 0x1532, pid);
    }
}

}  // namespace

void PollRazerHeadsets(PollContext& ctx) {
    PollBlackSharkV2HyperSpeed(ctx);
    PollBarracudaXChroma(ctx);
    PollRazerAvneraHeadset(ctx, 0x0528, L"Razer BlackShark V2 Pro (2020)", L"blackshark:0528");
    PollRazerAvneraHeadset(ctx, 0x0536, L"Razer Barracuda X (2021)", L"barracuda:0536");
    // Razer Nari (051C): the same status request on interface 5, from the Synapse capture in
    // Modzeleczek/RazerNariBatteryLevel and BrimDeck (Apache-2.0, RazerHeadsets.cs);
    // the level comes in coarse steps (100 / 80 / 50 / 30 / 10). Untested here.
    PollRazerAvneraHeadset(ctx, 0x051C, L"Razer Nari", L"razer:nari:051c", 5);
    PollBlackSharkV3X(ctx);
}
