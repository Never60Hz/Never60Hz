#pragma once
// Turns what the drivers see in one poll into the list the app shows, and remembers the last good battery
// reading of each device. Plain C++, no Windows calls, so it can be tested anywhere.
#include <ctime>
#include <map>
#include <set>
#include <string>
#include <utility>
#include <vector>

struct UsbId {
    unsigned short vid = 0, pid = 0;
    bool operator<(const UsbId& o) const { return vid != o.vid ? vid < o.vid : pid < o.pid; }
};

enum class Conn { Unknown, Wireless, Wired, Bluetooth };
enum class Status { Ok, Asleep, Unsupported, NotApplicable };

struct Reading {
    std::wstring key, name;
    bool headset = false;  // otherwise a mouse
    Conn conn = Conn::Unknown;
    Status status = Status::Unsupported;
    int percent = -1;  // -1 = unknown
    bool charging = false;
    bool pods = false;     // two earbuds with a level each; `percent` is the lower one
    int left = -1, right = -1;
    bool leftCharging = false, rightCharging = false;
    time_t readAt = 0;  // UTC time of the last good reading, 0 = never
    std::wstring diagnostic;
};

// One device as a driver reported it.
struct Seen {
    std::wstring key, name;
    bool headset = false;
    Conn conn = Conn::Wireless;
    int percent = -1;
    bool charging = false;
    bool asleep = false;
    bool connected = true;  // false: the receiver says the device is off or out of range
    int ageSec = 0;         // age of a reading the driver repeated from its own cache
    std::wstring diagnostic;
    std::set<UsbId> via;    // USB products the reading came through
};

class Tracker {
public:
    // `seen`: this poll's results. `present`: every USB product plugged in now. `silentOk`: vendor ids whose
    // drivers have not finished, so their devices keep the previous state instead of counting as missing.
    std::vector<Reading> Update(const std::vector<Seen>& seen, const std::set<UsbId>& present,
                                const std::set<unsigned short>& unfinishedVids, time_t now);

    // Drops remembered devices whose key starts with `prefix` (a better source reads them now).
    void Forget(const std::wstring& prefix);

private:
    struct Known {
        Reading last;
        std::set<UsbId> via;
        int misses = 0;
    };
    std::map<std::wstring, Known> known_;
};

// A reading from the one or two batteries of AirPods, -1 for a side that isn't known.
void SetPods(Reading& r, const std::vector<std::pair<int, bool>>& levelAndCharging, time_t readAt);

std::string ToJson(const std::vector<Reading>& devices, const std::vector<std::wstring>& notes);
std::string Utf8(const std::wstring& w);
