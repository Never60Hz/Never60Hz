// Bluetooth mice and headphones that Windows knows. The battery level is the one Windows itself keeps for the
// device (the value in Settings > Bluetooth & devices); nothing is sent to the device. Windows has none for AirPods,
// so theirs comes from what they broadcast.
// Adapted from PollBluetooth and helpers in BatteryHub's src/drivers/generic.cpp (GPL-3.0-or-later); changed to
// report only mice and headsets, to list connected ones without a level, and to skip loudspeakers.
#include <initguid.h>
#include "airpods_radio.h"
#include "winprops.h"
#include "upstream/drivers/battery_sanity.h"
#include "upstream/drivers/bluetooth_identity.h"

#include <cfgmgr32.h>
#include <devpkey.h>
#include <setupapi.h>

#include <algorithm>
#include <cwctype>
#include <map>

namespace {

const DEVPROPKEY kBtBattery = { { 0x104EA319, 0x6EE2, 0x4701, { 0xBD, 0x47, 0x8D, 0xDB, 0xF4, 0x25, 0xBB, 0xE5 } }, 2 };
const DEVPROPKEY kIsConnected = { { 0x83DA6326, 0x97A6, 0x4088, { 0x94, 0x53, 0xA1, 0x92, 0x3F, 0x57, 0x3B, 0x29 } }, 15 };
const DEVPROPKEY kClassOfDevice = { { 0x2BD67D8B, 0x8BEB, 0x48D5, { 0x87, 0xE0, 0x6C, 0xDA, 0x34, 0x28, 0x04, 0x0A } }, 10 };
const DEVPROPKEY kVendorId = { kClassOfDevice.fmtid, 7 }, kProductId = { kClassOfDevice.fmtid, 8 };

DeviceKind KindFromClassOfDevice(UINT32 cod) {
    UINT32 major = (cod >> 8) & 0x1F, minor = (cod >> 2) & 0x3F;
    if (major == 0x04) {
        if (minor == 1 || minor == 2 || minor == 6) return DeviceKind::Headset;  // headset, hands-free, headphones
        if (minor == 5 || minor == 7 || minor == 8 || minor == 10) return DeviceKind::Speaker;  // speaker, portable, car, hi-fi
        return DeviceKind::Other;
    }
    if (major == 0x05) {
        if ((minor & 0x0F) == 0x01 || (minor & 0x0F) == 0x02) return DeviceKind::Gamepad;
        if ((minor >> 4) == 1) return DeviceKind::Keyboard;
        if ((minor >> 4) == 2) return DeviceKind::Mouse;
    }
    return major == 0x02 ? DeviceKind::Phone : DeviceKind::Other;
}

DeviceKind KindFromCategory(const std::wstring& c) {
    if (c.rfind(L"Communication.Headset", 0) == 0 || c == L"Audio.Headphones") return DeviceKind::Headset;
    if (c.rfind(L"Audio.Speaker", 0) == 0) return DeviceKind::Speaker;
    if (c == L"Input.Mouse") return DeviceKind::Mouse;
    if (c == L"Input.Keyboard") return DeviceKind::Keyboard;
    if (c == L"Input.Gaming") return DeviceKind::Gamepad;
    if (c.rfind(L"Communication.Phone", 0) == 0) return DeviceKind::Phone;
    return DeviceKind::Other;
}

std::wstring StrProp(HDEVINFO di, SP_DEVINFO_DATA* dd, const DEVPROPKEY& key) {
    DEVPROPTYPE t;
    wchar_t buf[512] = {};
    if (SetupDiGetDevicePropertyW(di, dd, &key, &t, (PBYTE)buf, sizeof(buf) - 2 * sizeof(wchar_t), nullptr, 0) &&
        (t == DEVPROP_TYPE_STRING || t == DEVPROP_TYPE_STRING_LIST))
        return buf;  // the first entry of a list
    return L"";
}

std::wstring StripServiceSuffix(std::wstring n) {
    for (const wchar_t* suf : { L" Hands-Free AG Audio", L" Hands-Free AG", L" Hands-Free", L" Avrcp Transport", L" Stereo", L" Audio Gateway" }) {
        size_t l = wcslen(suf);
        if (n.size() > l && n.compare(n.size() - l, l, suf) == 0) return n.substr(0, n.size() - l);
    }
    return n;
}

struct Device {
    std::wstring name, serviceName, category;
    UINT32 cod = 0;
    bool haveMain = false, connected = false, serviceConnected = false;
    int percent = -1;
    USHORT apple = 0;  // Apple's product number
};

// Fills in both sides, -1 for a side that isn't known. With two connected pairs of one model nothing says which is which.
void AddPodLevels(DeviceStatus& s, USHORT model, bool twoPairs) {
    PodFinder::Answer a;
    if (twoPairs) a.why = L"two pairs of this model are connected";
    else a = FindAirPods(model);
    s.kind = DeviceKind::Headset;
    s.detail = a.why + L", model " + Hex4(model);
    if (!a.known && s.percent >= 0) return;  // Windows has a level after all
    s.unsupported = false;
    s.readTick = GetTickCount64() - a.ageSec * 1000ULL;
    s.batteries = { { L"Left", a.levels.left, a.levels.leftCharging }, { L"Right", a.levels.right, a.levels.rightCharging } };
    if (HasOneBattery(model)) s.batteries.pop_back();
}

}  // namespace

void PollBluetooth(PollContext& ctx) {
    HDEVINFO di = SetupDiGetClassDevsW(nullptr, nullptr, nullptr, DIGCF_ALLCLASSES | DIGCF_PRESENT);
    if (di == INVALID_HANDLE_VALUE) return;
    std::map<std::wstring, Device> devices;  // by Windows container id: one physical device
    SP_DEVINFO_DATA dd{ sizeof(dd) };
    for (DWORD i = 0; SetupDiEnumDeviceInfo(di, i, &dd); i++) {
        wchar_t inst[512];
        if (!SetupDiGetDeviceInstanceIdW(di, &dd, inst, 512, nullptr)) continue;
        if (wcsncmp(inst, L"BTHENUM\\", 8) && wcsncmp(inst, L"BTHLE\\", 6) && wcsncmp(inst, L"BTHLEDEVICE\\", 12)) continue;
        GUID container{};
        DEVPROPTYPE t;
        if (!SetupDiGetDevicePropertyW(di, &dd, &DEVPKEY_Device_ContainerId, &t, (PBYTE)&container, sizeof(container), nullptr, 0)) continue;
        wchar_t cid[64];
        StringFromGUID2(container, cid, 64);
        Device& d = devices[cid];
        if (!d.apple) d.apple = AppleModel(inst);
        std::wstring name = StrProp(di, &dd, DEVPKEY_Device_FriendlyName);
        if (name.empty()) name = StrProp(di, &dd, DEVPKEY_Device_DeviceDesc);
        DEVPROP_BOOLEAN conn = DEVPROP_FALSE;
        bool haveConn = SetupDiGetDevicePropertyW(di, &dd, &kIsConnected, &t, (PBYTE)&conn, sizeof(conn), nullptr, 0) && t == DEVPROP_TYPE_BOOLEAN;
        if (!wcsncmp(inst, L"BTHENUM\\DEV_", 12) || !wcsncmp(inst, L"BTHLE\\DEV_", 10)) {
            if (!name.empty()) d.name = name;
            UINT32 cod = 0;
            if (SetupDiGetDevicePropertyW(di, &dd, &kClassOfDevice, &t, (PBYTE)&cod, sizeof(cod), nullptr, 0) && t == DEVPROP_TYPE_UINT32) d.cod = cod;
            std::wstring cat = StrProp(di, &dd, DEVPKEY_DeviceContainer_Category);
            if (!cat.empty()) d.category = cat;
            UINT16 vid = 0, pid = 0;
            if (!d.apple && SetupDiGetDevicePropertyW(di, &dd, &kVendorId, &t, (PBYTE)&vid, sizeof(vid), nullptr, 0) && (vid == 0x004C || vid == 0x05AC) &&
                SetupDiGetDevicePropertyW(di, &dd, &kProductId, &t, (PBYTE)&pid, sizeof(pid), nullptr, 0)) d.apple = pid;
            if (haveConn) {  // a device can have a classic and an LE node: connected when either is
                d.haveMain = true;
                d.connected |= conn != DEVPROP_FALSE;
            }
        }
        BYTE pct = 0;
        if (!SetupDiGetDevicePropertyW(di, &dd, &kBtBattery, &t, &pct, sizeof(pct), nullptr, 0) || t != DEVPROP_TYPE_BYTE || pct > 100) continue;
        ULONG st = 0, prob = 0;
        if (CM_Get_DevNode_Status(&st, &prob, dd.DevInst, 0) == CR_SUCCESS && (st & DN_HAS_PROBLEM)) continue;
        bool live = !haveConn || conn != DEVPROP_FALSE;
        if (d.percent >= 0 && d.serviceConnected && !live) continue;  // prefer a live node
        d.percent = pct;
        d.serviceConnected = live;
        d.serviceName = StripServiceSuffix(name);
    }
    SetupDiDestroyDeviceInfoList(di);

    std::multiset<USHORT> airpods;
    for (const auto& e : devices)
        if (IsAirPods(e.second.apple) && e.second.haveMain && e.second.connected) airpods.insert(e.second.apple);
    ListenForAirPods({ airpods.begin(), airpods.end() });

    std::set<std::wstring> reported;  // already read by a brand driver over the Bluetooth link
    std::map<std::wstring, std::pair<USHORT, USHORT>> hidIds;
    for (const auto& c : ctx.colls) {
        std::wstring cont = HidContainer(c.path);
        if (cont.empty()) continue;
        hidIds[cont] = { c.vid, c.pid };
        if (ctx.IsClaimed(c.vid, c.pid)) reported.insert(cont);
    }
    for (auto& [cid, d] : devices) {
        if (reported.count(cid)) { ctx.btContainers.insert(cid); continue; }
        DeviceStatus s;
        s.key = L"bt:" + cid;
        s.btContainer = cid;
        s.name = !d.name.empty() ? d.name : d.serviceName;
        s.via = L"Bluetooth";
        s.connected = d.haveMain ? d.connected : d.serviceConnected;
        s.percent = battery_sanity::GenericLevel(d.percent, false);
        s.unsupported = s.percent < 0;
        s.kind = KindFromClassOfDevice(d.cod);
        if (s.kind == DeviceKind::Other) s.kind = KindFromCategory(d.category);
        auto ids = hidIds.find(cid);
        if (ids != hidIds.end()) {
            s.vid = ids->second.first;
            int keyboards = 0;
            for (const auto& c : ctx.colls)
                if (std::make_pair(c.vid, c.pid) == ids->second && c.page() == 1 && c.usage() == 6) keyboards++;
            if (s.kind == DeviceKind::Other) s.kind = KindFromCollections(ctx.colls, ids->second.first, ids->second.second);
            if (s.kind == DeviceKind::Mouse && keyboards >= 2) s.kind = DeviceKind::Keyboard;  // a keyboard with a knob
        }
        if (s.kind == DeviceKind::Other && !HasAny(Lower(s.name), { L"speaker", L"soundbar", L"audio" })) s.kind = GuessKind(s.name);
        if (airpods.count(d.apple) && s.connected) AddPodLevels(s, d.apple, airpods.count(d.apple) > 1);
        if (IsDuplicateBluetoothDevice(s, ctx.out)) continue;
        ctx.btContainers.insert(cid);
        if (s.kind != DeviceKind::Mouse && s.kind != DeviceKind::Headset) continue;
        if (s.name.empty()) s.name = s.kind == DeviceKind::Mouse ? L"Bluetooth mouse" : L"Bluetooth headphones";
        ctx.out.push_back(s);
    }
}
