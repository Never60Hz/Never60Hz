// The Razer reader against a simulated mouse receiver. (Upstream's razer_connection_test predates its current
// driver and fails there too, so this replaces it.)
#include "../src/upstream/drivers/drivers.h"
#include "check.h"

static std::vector<BYTE> g_req;
static bool g_online = true;
static int g_foreign = 0;  // replies to somebody else's (Synapse's) request to hand out first
bool HidDev::OpenFeatureOnly(const HidColl& c) { c_ = c; h_ = (HANDLE)1; return true; }
void HidDev::Close() { h_ = INVALID_HANDLE_VALUE; }
bool HidDev::SetFeature(const std::vector<BYTE>& q) {
    // Only: receiver slot list, battery level, charging state. All are "get" commands (bit 7 set).
    CHECK(q.size() == 91 && ((q[7] == 0x00 && q[8] == 0xBF) || (q[7] == 0x07 && (q[8] == 0x80 || q[8] == 0x84))));
    g_req = q;
    return true;
}
bool HidDev::GetFeature(BYTE, std::vector<BYTE>& r) {
    r = g_req;
    if (g_foreign > 0) { g_foreign--; r[7] = 0x0F; r[1] = 2; return true; }
    if (g_req[2] != 0x1F || g_req[7] == 0) r[1] = 5;  // not supported
    else {
        r[1] = g_online ? 2 : 4;
        r[10] = g_req[8] == 0x80 ? 128 : 1;
    }
    BYTE crc = 0;
    for (int i = 3; i < 89; i++) crc ^= r[i];
    r[89] = crc;
    return true;
}
std::wstring HidProduct(const HidColl&) { return L"Razer Viper V3 Pro Dongle"; }

int main() {
    PollContext c;
    HidColl h;
    h.vid = 0x1532; h.pid = 0x00C1; h.path = L"p"; h.caps.FeatureReportByteLength = 91;
    c.colls = { h };
    g_foreign = 1;
    PollRazer(c);
    CHECK(c.out.size() == 1 && c.out[0].percent == 50 && c.out[0].charging && c.out[0].kind == DeviceKind::Mouse);
    CHECK(!c.out.empty() && c.out[0].name == L"Razer Viper V3 Pro" && c.out[0].key == L"razer:00C1");
    PollContext d;
    d.colls = { h };
    g_online = false;
    PollRazer(d);
    CHECK(d.out.size() == 1 && d.out[0].asleep && d.out[0].connected && d.out[0].percent == -1);
    DONE();
}
