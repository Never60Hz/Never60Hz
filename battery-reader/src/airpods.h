#pragma once
// AirPods say their battery level in a short Bluetooth Low Energy broadcast. This part reads such a broadcast and
// decides which of the pairs in range is the one connected to this PC. Plain C++, no Windows calls.
#include <cstddef>
#include <cstdint>
#include <map>
#include <string>
#include <vector>

struct PodLevels {
    int left = -1, right = -1;  // percent in steps of 10, -1 = unknown
    bool leftCharging = false, rightCharging = false;
};

struct PodMessage : PodLevels {
    unsigned short model = 0;   // Apple's product number, the same one Windows has for the connected device
};

// The product number of an Apple Bluetooth device from its Windows instance id, 0 when it has none.
unsigned short AppleModel(const std::wstring& instanceId);

// AirPods whose broadcasts can be read. AirPods Max have one battery: both sides hold the same level.
bool IsAirPods(unsigned short model);
bool HasOneBattery(unsigned short model);

// `data` is the part after Apple's company number. False for everything but a battery broadcast of known AirPods.
bool ParsePodMessage(const uint8_t* data, size_t size, PodMessage& out);

class PodFinder {
public:
    struct Answer {
        bool known = false;
        PodLevels levels;
        int ageSec = 0;
        std::wstring why;  // for the copy button
    };
    // One broadcast, with its signal strength in dBm. The sender's address changes every few minutes.
    void Hear(uint64_t address, int dbm, const PodMessage& m, uint64_t nowMs);
    // The closest pair of this model, or nothing when another pair is about as close and says something else.
    Answer Find(unsigned short model, uint64_t nowMs);
    void Clear();

private:
    struct Source { PodMessage last; double dbm = 0; int count = 0; uint64_t at = 0; };
    struct Good { PodLevels levels; uint64_t at = 0; };
    std::map<uint64_t, Source> sources_;
    std::map<unsigned short, Good> good_;
};
