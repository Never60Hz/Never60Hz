#pragma once
// Finds the mice and headsets that no battery reader reported, and says whether they are wired.
#include <string>
#include <vector>

#include "upstream/drivers/drivers.h"

struct FixedId { USHORT vid, pid; const wchar_t* name; bool headset; };
const FixedId* FindWired(USHORT vid, USHORT pid);          // sold only with a cable
const FixedId* FindUnreadable(USHORT vid, USHORT pid);     // wireless, battery not readable with queries alone

// A mouse or headset seen on the system. `wired` is set only when that is confirmed.
struct Present { std::wstring key, name, why; bool headset, wired, wireless; USHORT vid, pid; };

// Everything the decision about one USB mouse needs, so it can be tested without hardware.
struct MouseFacts {
    USHORT vid = 0, pid = 0;
    std::wstring product;       // name from the device
    bool usb = false;
    bool digitizer = false;     // touchpad or drawing tablet
    bool keyboard = false;      // also has a keyboard collection
    int firstBootProtocol = 0;  // of its lowest-numbered interface: 1 keyboard, 2 mouse
    bool knownToReader = false; // a battery reader recognised it but got no answer
    bool noBatteryFeature = false;  // Logitech HID++ said there is no battery
    bool vendorPage = false;    // has a vendor-defined collection
};
enum class MouseVerdict { NotAMouse, Silent, List };
MouseVerdict JudgeMouse(const MouseFacts& f, Present& out);

struct AudioFacts {
    USHORT vid = 0, pid = 0;
    std::wstring instance;   // device instance id behind the audio endpoint
    std::wstring device;     // "HyperX Virtual Surround Sound"
    std::wstring endpoint;   // "Headset Earphone (HyperX Virtual Surround Sound)"
    unsigned formFactor = 0; // EndpointFormFactor: 3 headphones, 5 headset
    bool knownToReader = false;
};
bool JudgeAudio(const AudioFacts& f, Present& out, bool& silent);

std::vector<Present> FindUnread(const PollContext& ctx, const std::set<USHORT>& unfinishedVids, std::vector<std::wstring>& notes);
