// The Logitech reader against a simulated LIGHTSPEED receiver: a PRO 2 LIGHTSPEED on index 1 with unified battery.
#include "../src/upstream/drivers/drivers.h"
#include "check.h"

bool LogitechConfirmedWired(const PollContext& ctx, USHORT pid);
static std::vector<std::vector<BYTE>> g_queue;
static bool g_asleep = false, g_cable = false, g_battery = true;

HidColl Coll(USHORT pid, USHORT usage, USHORT len) {
    HidColl c;
    c.vid = 0x046D; c.pid = pid; c.iface = 2;
    c.caps.UsagePage = 0xFF00; c.caps.Usage = usage;
    c.caps.InputReportByteLength = c.caps.OutputReportByteLength = len;
    c.path = L"\\\\?\\hid#vid_046d&pid_" + Hex4(pid) + L"&mi_02&col0" + std::to_wstring(usage) + L"#8&1&0&0000#{x}";
    return c;
}
bool HidDev::Open(const HidColl& c) { c_ = c; h_ = (HANDLE)1; return true; }
void HidDev::Close() { h_ = INVALID_HANDLE_VALUE; }
void HidDev::Flush() {}
bool HidDev::Write(const std::vector<BYTE>& r, int) {
    const BYTE idx = r[1], feat = r[2], fnsw = r[3], fn = fnsw >> 4;
    const BYTE want = g_cable ? 0xFF : 1;
    std::vector<BYTE> a = { 0x11, idx, feat, fnsw };
    a.resize(20, 0);
    if (idx != want || g_asleep) { g_queue.push_back({ 0x10, idx, 0x8F, feat, fnsw, 0x09, 0 }); return true; }
    if (feat == 0 && fn == 1) { a[4] = 4; a[5] = 2; a[6] = r[6]; }
    else if (feat == 0 && fn == 0) {
        int id = r[4] << 8 | r[5];
        a[4] = id == 0x0005 ? 2 : id == 0x0003 ? 3 : id == 0x1004 && g_battery ? 6 : 0;
    } else if (feat == 2 && fn == 0) a[4] = 16;
    else if (feat == 2 && fn == 1) { const char* n = "PRO 2 LIGHTSPEED"; for (int i = r[4], k = 4; i < 16 && k < 20; i++, k++) a[k] = n[i]; }
    else if (feat == 2 && fn == 2) a[4] = 3;
    else if (feat == 3 && fn == 0) { a[4] = 1; a[5] = 0xAB; a[6] = 0xCD; a[7] = 0x12; a[8] = 0x34; }
    else if (feat == 6 && fn == 1) { a[4] = 87; a[5] = 8; a[6] = 1; }
    else CHECK(!"unexpected request");
    g_queue.push_back({ 0x11, idx, 0x09, 0x40, 1, 2, 3 });  // an unrelated event first
    g_queue.push_back(a);
    return true;
}
int HidDev::Read(std::vector<BYTE>& b, int ms) {
    if (g_queue.empty()) { Sleep(ms); return -1; }
    b = g_queue.front(); g_queue.erase(g_queue.begin());
    return (int)b.size();
}
std::wstring HidProduct(const HidColl&) { return g_cable ? L"PRO 2" : L"USB Receiver"; }
std::wstring HidContainer(const std::wstring&) { return L""; }

int main() {
    PollContext ctx;
    ctx.colls = { Coll(0xC54D, 1, 7), Coll(0xC54D, 2, 20) };
    PollLogitech(ctx);
    CHECK(ctx.out.size() == 1);
    if (ctx.out.size() == 1) {
        const auto& s = ctx.out[0];
        CHECK(s.percent == 87 && s.charging && s.kind == DeviceKind::Mouse);
        CHECK(s.name == L"Logitech PRO 2 LIGHTSPEED");
        CHECK(s.key == L"logi:unit:ABCD1234");
    }
    CHECK(ctx.IsClaimed(0x046D, 0xC54D));
    ctx.out.clear(); ctx.claimed.clear();
    g_asleep = true;
    PollLogitech(ctx);
    CHECK(ctx.out.empty() && ctx.IsClaimed(0x046D, 0xC54D));  // stays known while asleep
    // A mouse on its cable without a battery feature is confirmed wired; with one, or without an answer, it is not.
    g_asleep = false; g_cable = true; g_battery = false;
    ctx.colls = { Coll(0xC0FE, 1, 7), Coll(0xC0FE, 2, 20) };
    CHECK(LogitechConfirmedWired(ctx, 0xC0FE));
    g_battery = true;
    CHECK(!LogitechConfirmedWired(ctx, 0xC0FE));
    g_battery = false; g_asleep = true;
    CHECK(!LogitechConfirmedWired(ctx, 0xC0FE));
    DONE();
}
