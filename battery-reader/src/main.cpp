// battery-reader: prints the connected mice and headsets with their battery level as JSON lines.
//   battery-reader --watch 30    one line now and one every 30 s, until stdin closes
//   battery-reader --once        one line
// It only asks devices for their battery level, name and connection. It changes no setting and starts no program.
#include <windows.h>
#include <objbase.h>

#include <algorithm>
#include <cstdio>
#include <memory>
#include <mutex>

#include "ghub.h"
#include "inventory.h"
#include "tracker.h"
#include "upstream/drivers/drivers.h"
#include "winprops.h"

namespace {

struct Result {
    std::vector<DeviceStatus> devices;
    std::set<std::pair<USHORT, USHORT>> claimed, lookedUp;
    std::vector<std::wstring> notes;
};

struct Brand {
    const wchar_t* name;
    std::vector<USHORT> vids;
    void (*poll)(PollContext&, Result&);
    // Set while a poll runs; a brand that is still busy is not started again.
    HANDLE thread = nullptr;
    std::shared_ptr<Result> result;
};

// Logitech products are polled one at a time, so that a reading can be tied to the receiver it came through
// (its key names the mouse, not the receiver). The pid is kept in DeviceStatus::detail as "@046D:C54D".
void PollLogitechFamily(PollContext& ctx, Result& r) {
    std::set<std::pair<USHORT, USHORT>> products;
    for (const auto& c : ctx.colls) products.insert({ c.vid, c.pid });
    for (auto id : products) {
        if (FindUnreadable(id.first, id.second) || FindWired(id.first, id.second)) continue;
        PollContext one;
        for (const auto& c : ctx.colls)
            if (c.vid == id.first && c.pid == id.second) one.colls.push_back(c);
        PollLogitechG735(one);
        PollLogitechCenturion(one);
        PollLogitechG321(one);
        PollAstro(one);
        PollLogitech(one);
        for (auto& s : one.out) {
            s.detail = L"@" + Hex4(id.first) + L":" + Hex4(id.second);
            ctx.out.push_back(s);
        }
        ctx.claimed.insert(one.claimed.begin(), one.claimed.end());
        ctx.lookedUp.insert(one.lookedUp.begin(), one.lookedUp.end());
    }
    // G HUB only fills in when the direct way has never read a Logitech mouse or headset: it repeats old levels
    // for sleeping devices, which would look like fresh ones.
    static bool directWorks = false;
    for (const auto& s : ctx.out)
        directWorks |= s.percent >= 0 && (s.kind == DeviceKind::Mouse || s.kind == DeviceKind::Headset);
    if (directWorks || products.empty()) return;
    std::wstring error;
    for (const GHubDevice& g : ReadGHub(error)) {
        DeviceStatus s;
        s.key = L"ghub:" + g.id;
        s.name = Lower(g.name).rfind(L"logitech", 0) == 0 ? g.name : L"Logitech " + g.name;
        s.kind = g.headset ? DeviceKind::Headset : DeviceKind::Mouse;
        s.via = L"Logitech G HUB";
        s.percent = g.percent;
        s.charging = g.charging;
        ctx.out.push_back(s);
    }
    if (!error.empty()) r.notes.push_back(error);
}

// Wired models and the ones that need more than a battery query are never contacted.
void KeepReadable(PollContext& ctx) {
    ctx.colls.erase(std::remove_if(ctx.colls.begin(), ctx.colls.end(), [](const HidColl& c) {
        return FindWired(c.vid, c.pid) || FindUnreadable(c.vid, c.pid);
    }), ctx.colls.end());
}

Brand g_brands[] = {
    { L"Logitech", { 0x046D, 0x9886 }, PollLogitechFamily },
    { L"Razer", { 0x1532 }, [](PollContext& c, Result&) { KeepReadable(c); PollRazerHeadsets(c); PollRazerKrakenV3Pro(c); PollRazer(c); } },
    { L"Corsair", { 0x1B1C }, [](PollContext& c, Result&) { KeepReadable(c); PollCorsair(c); } },
    { L"SteelSeries", { 0x1038 }, [](PollContext& c, Result&) { KeepReadable(c); PollSteelSeriesElite(c); PollSteelSeriesOmni(c); PollSteelSeries(c); } },
    { L"HyperX", { 0x03F0, 0x0951 }, [](PollContext& c, Result&) { KeepReadable(c); PollHyperX(c); } },
    { L"ASUS ROG", { 0x0B05 }, [](PollContext& c, Result&) { KeepReadable(c); PollRog(c); } },
};

struct Job { Brand* brand; std::vector<HidColl> colls; std::shared_ptr<Result> result; };

DWORD WINAPI RunBrand(LPVOID p) {
    std::unique_ptr<Job> job((Job*)p);
    PollContext ctx;
    ctx.colls = std::move(job->colls);
    try {
        job->brand->poll(ctx, *job->result);
    } catch (...) {
        job->result->notes.push_back(std::wstring(job->brand->name) + L": reading failed");
    }
    job->result->devices = std::move(ctx.out);
    job->result->claimed = std::move(ctx.claimed);
    job->result->lookedUp = std::move(ctx.lookedUp);
    return 0;
}

Seen ToSeen(const DeviceStatus& s, const std::set<UsbId>& brandProducts) {
    Seen r;
    r.key = s.key;
    r.name = s.name;
    r.headset = s.kind == DeviceKind::Headset;
    r.percent = s.percent;
    r.charging = s.charging;
    r.asleep = s.asleep;
    r.connected = s.connected;
    if (s.readTick) r.ageSec = (int)((GetTickCount64() - s.readTick) / 1000);
    // A device with a battery is wireless, also while it charges on its cable.
    r.conn = !s.btContainer.empty() ? Conn::Bluetooth : Conn::Wireless;
    r.diagnostic = s.via;
    if (s.millivolts) r.diagnostic += L", " + std::to_wstring(s.millivolts) + L" mV";
    if (s.percentFromVoltage) r.diagnostic += L" (level estimated from the voltage)";
    if (!s.levelText.empty()) r.diagnostic += L", reports only: " + s.levelText;
    // Which USB product must stay plugged in for "asleep" to make sense: the one the key or the poll names,
    // else everything of the brand that was there.
    unsigned v = 0, p = 0;
    if (swscanf(s.detail.c_str(), L"@%4x:%4x", &v, &p) == 2) {
        r.via = { UsbId{ (USHORT)v, (USHORT)p } };
        r.diagnostic += L", " + Hex4((USHORT)v) + L":" + Hex4((USHORT)p);
        return r;
    }
    if (!s.detail.empty()) r.diagnostic += L", " + s.detail;
    for (const UsbId& id : brandProducts)
        if (s.key.find(Hex4(id.pid)) != std::wstring::npos) r.via.insert(id);
    if (r.via.empty()) r.via = brandProducts;
    return r;
}

struct Poller {
    Tracker tracker;

    // One poll. Returns the JSON line; `late` is set when a brand did not finish within `waitMs`.
    std::string Run(DWORD waitMs, bool& late) {
        const ULONGLONG start = GetTickCount64();
        std::vector<HidColl> colls = EnumHid();
        for (Brand& b : g_brands) {
            if (b.thread) continue;  // still busy with an earlier poll
            auto* job = new Job{ &b, {}, std::make_shared<Result>() };
            for (const auto& c : colls)
                if (std::find(b.vids.begin(), b.vids.end(), c.vid) != b.vids.end()) job->colls.push_back(c);
            b.result = job->result;
            b.thread = CreateThread(nullptr, 0, RunBrand, job, 0, nullptr);
            if (!b.thread) { delete job; b.result.reset(); }
        }
        late = false;
        PollContext all;
        all.colls = colls;
        std::vector<Seen> seen;
        std::vector<std::wstring> notes;
        std::set<USHORT> unfinished;
        std::set<UsbId> present;
        for (const auto& c : colls) present.insert({ c.vid, c.pid });
        for (Brand& b : g_brands) {
            ULONGLONG used = GetTickCount64() - start;
            if (!b.thread || WaitForSingleObject(b.thread, used < waitMs ? (DWORD)(waitMs - used) : 0) != WAIT_OBJECT_0) {
                unfinished.insert(b.vids.begin(), b.vids.end());
                notes.push_back(std::wstring(b.name) + L": still reading");
                late = true;
                continue;
            }
            CloseHandle(b.thread);
            b.thread = nullptr;
            std::shared_ptr<Result> r = b.result;
            std::set<UsbId> mine;
            for (const UsbId& id : present)
                if (std::find(b.vids.begin(), b.vids.end(), id.vid) != b.vids.end()) mine.insert(id);
            for (const auto& s : r->devices) {
                all.out.push_back(s);
                if (&b == &g_brands[0] && s.percent >= 0 && s.key.rfind(L"ghub:", 0) != 0) tracker.Forget(L"ghub:");
                if (!s.btContainer.empty()) all.btContainers.insert(s.btContainer);
                if (s.kind == DeviceKind::Mouse || s.kind == DeviceKind::Headset) seen.push_back(ToSeen(s, mine));
            }
            all.claimed.insert(r->claimed.begin(), r->claimed.end());
            all.lookedUp.insert(r->lookedUp.begin(), r->lookedUp.end());
            notes.insert(notes.end(), r->notes.begin(), r->notes.end());
        }

        std::vector<Reading> extra;  // present, but without a battery level
        const size_t before = all.out.size();
        PollBluetooth(all);
        for (size_t i = before; i < all.out.size(); i++) {
            const DeviceStatus& s = all.out[i];
            if (!s.batteries.empty()) {  // AirPods: a level for each side, or none (they do not go through the tracker)
                Reading r;
                r.key = s.key;
                r.name = s.name;
                r.headset = true;
                r.conn = Conn::Bluetooth;
                r.diagnostic = s.detail;
                std::vector<std::pair<int, bool>> sides;
                for (const auto& b : s.batteries) sides.push_back({ b.percent, b.charging });
                SetPods(r, sides, time(nullptr) - (time_t)((GetTickCount64() - s.readTick) / 1000));
                extra.push_back(r);
                continue;
            }
            if (!s.unsupported) { seen.push_back(ToSeen(s, {})); continue; }
            if (!s.connected) continue;  // paired but not here
            Reading r;
            r.key = s.key;
            r.name = s.name;
            r.headset = s.kind == DeviceKind::Headset;
            r.conn = Conn::Bluetooth;
            r.diagnostic = L"Windows has no battery level for it";
            extra.push_back(r);
        }
        for (const Present& p : FindUnread(all, unfinished, notes)) {
            Reading r;
            r.key = p.key;
            r.name = p.name;
            r.headset = p.headset;
            r.conn = p.wired ? Conn::Wired : p.wireless ? Conn::Wireless : Conn::Unknown;
            r.status = p.wired ? Status::NotApplicable : Status::Unsupported;
            r.diagnostic = p.why + (p.vid ? L", " + Hex4(p.vid) + L":" + Hex4(p.pid) : L"");
            extra.push_back(r);
        }
        std::vector<Reading> list = tracker.Update(seen, present, unfinished, time(nullptr));
        // A device the tracker still shows (asleep, last level) is not listed a second time as unread.
        for (const Reading& r : extra) {
            bool shown = false;
            for (const Reading& o : list) shown |= o.key == r.key || (o.headset == r.headset && Lower(o.name) == Lower(r.name));
            if (!shown) list.push_back(r);
        }
        return ToJson(list, notes);
    }
};

bool Print(const std::string& line) {
    std::string s = line + "\n";
    DWORD n = 0;
    return WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), s.data(), (DWORD)s.size(), &n, nullptr) && n == s.size();
}

DWORD WINAPI WatchStdin(LPVOID) {
    HANDLE in = GetStdHandle(STD_INPUT_HANDLE);
    char buf[64];
    DWORD n = 0;
    while (ReadFile(in, buf, sizeof(buf), &n, nullptr) && n) {}
    ExitProcess(0);
}

}  // namespace

int wmain(int argc, wchar_t** argv) {
    // Load system libraries from System32 only, never from the current folder or PATH.
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    int seconds = -1;
    if (argc == 2 && !wcscmp(argv[1], L"--once")) seconds = 0;
    if (argc == 3 && !wcscmp(argv[1], L"--watch")) seconds = _wtoi(argv[2]);
    if (seconds < 0 || (argc == 3 && (seconds < 5 || seconds > 3600))) {
        fputs("usage: battery-reader --once | --watch <5..3600 seconds>\n", stderr);
        return 2;
    }
    if (seconds) {
        HANDLE t = CreateThread(nullptr, 0, WatchStdin, nullptr, 0, nullptr);
        if (t) CloseHandle(t);
    }
    if (FAILED(CoInitializeEx(nullptr, COINIT_MULTITHREADED))) fputs("COM is not available: USB headsets without a battery reader are not listed\n", stderr);
    Poller poller;
    for (;;) {
        const ULONGLONG start = GetTickCount64();
        bool late = false;
        if (!Print(poller.Run(7000, late))) ExitProcess(1);  // the app is gone
        // A slow device: print a second line as soon as it is done instead of at the next turn.
        if (seconds && late && Print(poller.Run(20000, late)) == false) ExitProcess(1);
        if (!seconds) ExitProcess(0);
        const ULONGLONG used = GetTickCount64() - start, turn = (ULONGLONG)seconds * 1000;
        Sleep(used < turn ? (DWORD)(turn - used) : 1000);
    }
}
