// A simulated USB bus that replaces upstream/hid.cpp, so the real program can be run without hardware:
//  * 046D:C54D receiver with a PRO 2 LIGHTSPEED that falls asleep 3 s after the start
//  * 1038:12AD Arctis 7 headset at 55 %, switched off after 8 s
//  * 1532:0555 BlackShark V2 Pro (2023), which must never be written to
#include "../src/upstream/drivers/drivers.h"
#include <cwctype>

static const ULONGLONG g_start = GetTickCount64();
static ULONGLONG Age() { return GetTickCount64() - g_start; }
static std::vector<std::vector<BYTE>> g_logi, g_arctis;

static HidColl Coll(USHORT vid, USHORT pid, USHORT page, USHORT usage, USHORT in, USHORT out) {
    HidColl c;
    c.vid = vid; c.pid = pid; c.iface = 2;
    c.caps.UsagePage = page; c.caps.Usage = usage;
    c.caps.InputReportByteLength = in; c.caps.OutputReportByteLength = out;
    c.path = L"\\\\?\\hid#vid_" + Hex4(vid) + L"&pid_" + Hex4(pid) + L"&mi_02&col0" + std::to_wstring(usage & 7) + L"#8&1&0&0000#{x}";
    return c;
}
std::vector<HidColl> EnumHid() {
    return { Coll(0x046D, 0xC54D, 0xFF00, 1, 7, 7), Coll(0x046D, 0xC54D, 0xFF00, 2, 20, 20),
             Coll(0x1038, 0x12AD, 0xFF43, 0x0202, 31, 31), Coll(0x1532, 0x0555, 0xFF00, 1, 64, 64) };
}
bool HidDev::Open(const HidColl& c) { c_ = c; h_ = (HANDLE)1; return true; }
bool HidDev::OpenReadOnly(const HidColl& c) { return Open(c); }
bool HidDev::OpenFeatureOnly(const HidColl& c) { return Open(c); }
void HidDev::Close() { h_ = INVALID_HANDLE_VALUE; }
void HidDev::Flush() {}
bool HidDev::Write(const std::vector<BYTE>& r, int) {
    if (c_.vid == 0x1532) { fputs("WROTE TO AN EXCLUDED DEVICE\n", stderr); ExitProcess(9); }
    if (c_.vid == 0x1038) {
        std::vector<BYTE> a(31, 0);
        a[0] = 6; a[1] = r[1]; a[2] = Age() < 8000 ? 55 : 0;
        g_arctis.push_back(a);
        return true;
    }
    const BYTE idx = r[1], feat = r[2], fnsw = r[3], fn = fnsw >> 4;
    std::vector<BYTE> a = { 0x11, idx, feat, fnsw };
    a.resize(20, 0);
    if (idx != 1 || Age() > 3000) { g_logi.push_back({ 0x10, idx, 0x8F, feat, fnsw, 0x09, 0 }); return true; }
    if (feat == 0 && fn == 1) { a[4] = 4; a[5] = 2; a[6] = r[6]; }
    else if (feat == 0) {
        int id = r[4] << 8 | r[5];
        a[4] = id == 0x0005 ? 2 : id == 0x0003 ? 3 : id == 0x1004 ? 6 : 0;
    } else if (feat == 2 && fn == 0) a[4] = 16;
    else if (feat == 2 && fn == 1) { const char* n = "PRO 2 LIGHTSPEED"; for (int i = r[4], k = 4; i < 16 && k < 20; i++, k++) a[k] = n[i]; }
    else if (feat == 2 && fn == 2) a[4] = 3;
    else if (feat == 3) { a[4] = 1; a[5] = 0xAB; a[6] = 0xCD; a[7] = 0x12; a[8] = 0x34; }
    else if (feat == 6) { a[4] = 87; a[5] = 8; }
    g_logi.push_back(a);
    return true;
}
int HidDev::Read(std::vector<BYTE>& b, int ms) {
    auto& q = c_.vid == 0x1038 ? g_arctis : g_logi;
    if (q.empty()) { Sleep(ms); return -1; }
    b = q.front(); q.erase(q.begin());
    return (int)b.size();
}
int HidDev::WriteAndRead(const std::vector<BYTE>&, std::vector<BYTE>&, int, bool*) { return -1; }
int HidDev::SetOutputAndRead(const std::vector<BYTE>&, std::vector<BYTE>&, int) { return -1; }
bool HidDev::SetFeature(const std::vector<BYTE>&) { return false; }
bool HidDev::GetFeature(BYTE, std::vector<BYTE>&) { return false; }
bool HidDev::GetInputReport(BYTE, std::vector<BYTE>&) { return false; }
std::wstring HidProduct(const HidColl&) { return L"USB Receiver"; }
