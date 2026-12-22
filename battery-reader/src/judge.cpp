// The decisions of the inventory pass, free of Windows device calls.
#include "inventory.h"
#include "winprops.h"

namespace {

const FixedId kWired[] = {
#include "wired_ids.inc"
};

// Wireless headsets that known protocols can only read by switching the dongle into another mode or by sending
// a handshake first (some pause the sound or have made headsets go mute). This program only sends queries.
const FixedId kUnreadable[] = {
    { 0x1532, 0x0555, L"Razer BlackShark V2 Pro (2023)", true },
    { 0x1532, 0x0A49, L"Razer BlackShark V2 Pro (Xbox)", true },
    { 0x1532, 0x053A, L"Razer Barracuda Pro", true },
    { 0x1532, 0x054E, L"Razer Barracuda X (2022)", true },
    { 0x1532, 0x0550, L"Razer Barracuda X (2022)", true },
    { 0x1532, 0x0552, L"Razer Barracuda X (2022)", true },
    { 0x1532, 0x0576, L"Razer BlackShark V3 Pro", true },
    { 0x1532, 0x0577, L"Razer BlackShark V3 Pro", true },
    { 0x1532, 0x0579, L"Razer BlackShark V3", true },
    { 0x1532, 0x057A, L"Razer BlackShark V3", true },
    { 0x1532, 0x0A4E, L"Razer BlackShark V3 Pro (Xbox)", true },
    { 0x1532, 0x0A55, L"Razer BlackShark V3 Pro (Xbox)", true },
    { 0x1532, 0x101B, L"Razer BlackShark V3 Pro (PlayStation)", true },
    { 0x046D, 0x0ADF, L"Logitech G435", true },
    { 0x046D, 0x0ACB, L"Logitech G435", true },
    { 0x4C4A, 0x4155, L"Logitech G435", true },
};

template <size_t N>
const FixedId* Find(const FixedId (&list)[N], USHORT vid, USHORT pid) {
    for (const FixedId& f : list)
        if (f.vid == vid && f.pid == pid) return &f;
    return nullptr;
}

bool SaysWireless(const std::wstring& low) {
    return HasAny(low, { L"wireless", L"receiver", L"dongle", L"2.4g", L"bluetooth", L"lightspeed", L"hyperspeed", L"slipstream", L"speednova" });
}
bool SaysWired(const std::wstring& low) { return HasAny(low, { L"wired" }); }
std::wstring Id(USHORT vid, USHORT pid) { return Hex4(vid) + L":" + Hex4(pid); }

}  // namespace

const FixedId* FindWired(USHORT vid, USHORT pid) { return Find(kWired, vid, pid); }
const FixedId* FindUnreadable(USHORT vid, USHORT pid) { return Find(kUnreadable, vid, pid); }

MouseVerdict JudgeMouse(const MouseFacts& f, Present& out) {
    if (!f.usb || f.digitizer) return MouseVerdict::NotAMouse;  // touchpads, tablets, virtual mice
    const FixedId* wired = FindWired(f.vid, f.pid);
    if (wired && wired->headset) return MouseVerdict::NotAMouse;
    const std::wstring low = Lower(f.product);
    if (!wired) {
        const FixedId* unreadable = FindUnreadable(f.vid, f.pid);
        if (unreadable) return MouseVerdict::NotAMouse;  // a headset dongle: the audio pass names it
        if (HasAny(low, { L"keyboard", L"headset", L"controller", L"gamepad", L"tablet", L"touch", L"kvm" })) return MouseVerdict::NotAMouse;
        bool named = HasAny(low, { L"mouse", L"mice", L"trackball" });
        // Keyboards often carry a mouse collection for a knob or macros, and mice a keyboard one for their
        // buttons. The first interface says which of the two the device mainly is.
        if (!named && f.firstBootProtocol != 2 && f.keyboard) return MouseVerdict::NotAMouse;
    }
    out = Present{ L"usb:" + Id(f.vid, f.pid), f.product, L"", false, false, false, f.vid, f.pid };
    if (wired) {
        out.wired = true;
        out.name = wired->name;
        out.why = L"known wired model";
        return MouseVerdict::List;
    }
    if (f.noBatteryFeature) {
        out.wired = true;
        out.why = L"on USB and reports no battery";
    } else if (f.vid == 0x046D && (f.pid >> 8) == 0xC0 && !f.vendorPage) {
        out.wired = true;  // Logitech numbers its corded mice C0xx; the wireless ones there also have a vendor page
        out.why = L"Logitech corded mouse number";
    } else if (SaysWired(low)) {
        out.wired = true;
        out.why = L"the device calls itself wired";
    } else {
        out.wireless = SaysWireless(low);
        // These readers know the product exactly, so no answer means the mouse behind the receiver is off or asleep.
        bool exact = f.vid == 0x1038 || f.vid == 0x03F0 || f.vid == 0x0951;
        if (f.knownToReader && (exact || ((f.vid == 0x046D || f.vid == 0x1B1C) && out.wireless))) return MouseVerdict::Silent;
        out.why = L"no battery answer";
    }
    if (out.name.empty()) out.name = L"USB mouse";
    return MouseVerdict::List;
}

bool JudgeAudio(const AudioFacts& f, Present& out, bool& silent) {
    silent = false;
    const std::wstring inst = Lower(f.instance), low = Lower(f.device + L" " + f.endpoint);
    const bool formHeadset = f.formFactor == 3 || f.formFactor == 5;
    if (inst.find(L"hdaudio\\") != std::wstring::npos) {  // the PC's own headphone socket
        if (!formHeadset) return false;
        out = Present{ L"jack:" + f.device, f.endpoint.empty() ? L"Headphones" : f.endpoint, L"headphone socket", true, true, false, 0, 0 };
        return true;
    }
    if (inst.find(L"usb\\vid_") == std::wstring::npos) return false;  // Bluetooth has its own pass; the rest is virtual
    const FixedId* wired = FindWired(f.vid, f.pid);
    const FixedId* unreadable = FindUnreadable(f.vid, f.pid);
    if ((wired && !wired->headset)) return false;
    if (!wired && !unreadable) {
        bool named = HasAny(low, { L"headset", L"headphone", L"earphone", L"earbud", L"arctis", L"blackshark", L"barracuda", L"kraken", L"hyperx cloud", L"virtuoso" });
        if (!formHeadset && !named) return false;
        if (HasAny(low, { L"webcam", L"camera", L"microphone", L"speaker bar", L"soundbar" })) return false;
    }
    if (f.knownToReader && !wired && !unreadable) { silent = true; return false; }
    out = Present{ L"usb:" + Id(f.vid, f.pid), f.device.empty() ? f.endpoint : f.device, L"", true, false, false, f.vid, f.pid };
    if (wired) {
        out.wired = true;
        out.name = wired->name;
        out.why = L"known wired model";
    } else if (unreadable) {
        out.wireless = true;
        out.name = unreadable->name;
        out.why = L"this model needs more than a battery query, so it is not read";
    } else {
        out.wired = SaysWired(low);
        out.wireless = !out.wired && SaysWireless(low);
        out.why = out.wired ? L"the device calls itself wired" : L"no battery reader for this headset";
    }
    if (out.name.empty()) out.name = L"USB headset";
    return true;
}
