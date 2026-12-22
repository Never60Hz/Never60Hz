#include "../src/inventory.h"
#include "../src/winprops.h"
#include "check.h"

static MouseFacts M(USHORT vid, USHORT pid, const wchar_t* name) {
    MouseFacts f; f.vid = vid; f.pid = pid; f.product = name; f.usb = true; f.firstBootProtocol = 2; return f;
}

int main() {
    Present p;
    CHECK(JudgeMouse(M(0x046D, 0xC08B, L"G502 HERO"), p) == MouseVerdict::List && p.wired && p.name == L"Logitech G502 Hero");
    CHECK(JudgeMouse(M(0x1532, 0x0084, L"Razer DeathAdder V2"), p) == MouseVerdict::List && p.wired);
    CHECK(JudgeMouse(M(0x046D, 0xC077, L"USB Optical Mouse"), p) == MouseVerdict::List && p.wired);
    MouseFacts f = M(0x046D, 0xC0FE, L"G999"); f.vendorPage = true; f.knownToReader = true;
    CHECK(JudgeMouse(f, p) == MouseVerdict::List && !p.wired);  // not proven
    f.noBatteryFeature = true;
    CHECK(JudgeMouse(f, p) == MouseVerdict::List && p.wired);
    // unknown brand: never claimed to be wired
    CHECK(JudgeMouse(M(0x1234, 0x0001, L"USB Optical Mouse"), p) == MouseVerdict::List && !p.wired && !p.wireless);
    CHECK(JudgeMouse(M(0x1234, 0x0002, L"2.4G Wireless Receiver"), p) == MouseVerdict::List && p.wireless);
    // receivers whose mouse has not answered yet are silent, not "unsupported"
    f = M(0x046D, 0xC54D, L"USB Receiver"); f.knownToReader = true; f.vendorPage = true;
    CHECK(JudgeMouse(f, p) == MouseVerdict::Silent);
    f = M(0x1038, 0x1838, L"SteelSeries Aerox 3"); f.knownToReader = true;
    CHECK(JudgeMouse(f, p) == MouseVerdict::Silent);
    // keyboards with a mouse collection, touchpads, tablets, virtual mice
    f = M(0x3434, 0x0110, L"Keychron Q1"); f.keyboard = true; f.firstBootProtocol = 1;
    CHECK(JudgeMouse(f, p) == MouseVerdict::NotAMouse);
    f = M(0x04F3, 0x1111, L"Pad"); f.digitizer = true;
    CHECK(JudgeMouse(f, p) == MouseVerdict::NotAMouse);
    f = M(0x046D, 0xC232, L"Virtual"); f.usb = false;
    CHECK(JudgeMouse(f, p) == MouseVerdict::NotAMouse);

    bool silent = false;
    AudioFacts a; a.vid = 0x1532; a.pid = 0x0555; a.instance = L"{1}.USB\\VID_1532&PID_0555&MI_00\\1"; a.device = L"BlackShark"; a.formFactor = 1;
    CHECK(JudgeAudio(a, p, silent) && p.wireless && !p.wired && p.name == L"Razer BlackShark V2 Pro (2023)");
    a.pid = 0x0527;
    CHECK(JudgeAudio(a, p, silent) && p.wired);
    a = {}; a.vid = 0x1234; a.pid = 1; a.instance = L"{1}.USB\\VID_1234&PID_0001&MI_00\\1"; a.device = L"USB Speakers"; a.endpoint = L"Speakers (USB Speakers)"; a.formFactor = 1;
    CHECK(!JudgeAudio(a, p, silent) && !silent);
    a.device = L"Acme Headset"; a.formFactor = 5;
    CHECK(JudgeAudio(a, p, silent) && !p.wired && !p.wireless);
    a.knownToReader = true;
    CHECK(!JudgeAudio(a, p, silent) && silent);
    a = {}; a.instance = L"{1}.HDAUDIO\\FUNC_01&VEN_10EC\\4"; a.device = L"Realtek"; a.endpoint = L"Headphones (Realtek)"; a.formFactor = 3;
    CHECK(JudgeAudio(a, p, silent) && p.wired);
    a.formFactor = 1;
    CHECK(!JudgeAudio(a, p, silent));
    a = {}; a.instance = L"{1}.BTHENUM\\X"; a.formFactor = 3;
    CHECK(!JudgeAudio(a, p, silent));
    DONE();
}
