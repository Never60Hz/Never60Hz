// The layout of the broadcast, the product numbers and the -80 dBm and 10 dB limits come from AirPodsDesktop
// (https://github.com/SpriteOvO/AirPodsDesktop, GPL-3.0-or-later, Copyright (C) 2021-2022 SpriteOvO),
// Source/Core/AppleCP.h, AppleCP.cpp and AirPodsStateManager.cpp. Rewritten for Never60Hz, 2026-12-22.
#include "airpods.h"

#include <cstdlib>
#include <cwchar>
#include <cwctype>

namespace {

constexpr int kNoSignalValue = -127;        // Windows says this when it did not measure the signal
constexpr double kFarthest = -80;           // dBm; weaker than this is not at this PC
constexpr double kClearlyCloser = 10;       // dB
constexpr uint64_t kHeardMs = 30000;        // a sender counts for this long
constexpr uint64_t kKeepMs = 5 * 60000;     // a good level stays this long when a later look can't tell

// Colors and cases of one model can have their own number. Compare by the first one.
unsigned short SameModel(unsigned short m) { return m == 0x2036 ? 0x2030 : m == 0x202D ? 0x201F : m; }

int Percent(int step) { return step <= 10 ? step * 10 : -1; }

// Two pods of one pair know the same levels, at most a step apart.
bool CouldBeOnePair(const PodLevels& a, const PodLevels& b) {
    bool left = a.left >= 0 && b.left >= 0, right = a.right >= 0 && b.right >= 0;
    if (left && std::abs(a.left - b.left) > 10) return false;
    if (right && std::abs(a.right - b.right) > 10) return false;
    return left || right;
}

}  // namespace

unsigned short AppleModel(const std::wstring& instanceId) {
    // BTHENUM\{service}_VID&0001004C_PID&2014\...: four digits for who gave out the maker number, then the number.
    std::wstring s = instanceId;
    for (auto& c : s) c = (wchar_t)towlower(c);
    size_t v = s.find(L"_vid&"), p = s.find(L"_pid&");
    if (v == std::wstring::npos || p != v + 13) return 0;
    const std::wstring maker = s.substr(v + 5, 8);
    if (maker != L"0001004c" && maker != L"000205ac") return 0;
    return (unsigned short)wcstoul(s.substr(p + 5, 4).c_str(), nullptr, 16);
}

bool HasOneBattery(unsigned short model) { return model == 0x200A || SameModel(model) == 0x201F; }

bool IsAirPods(unsigned short model) {
    switch (SameModel(model)) {
    case 0x2002: case 0x200F: case 0x2013:              // AirPods 1, 2, 3
    case 0x2019: case 0x201B: case 0x2030:              // AirPods 4, 4 with noise cancelling, 5
    case 0x200E: case 0x2014: case 0x2024: case 0x2027: // AirPods Pro 1, 2, 2 with USB-C, 3
        return true;
    }
    return HasOneBattery(model);
}

bool ParsePodMessage(const uint8_t* d, size_t size, PodMessage& out) {
    // 07 = headphones near by, 19 = 25 bytes follow, 01 = already paired with someone.
    if (size != 27 || d[0] != 0x07 || d[1] != 0x19 || d[2] != 0x01) return false;
    PodMessage m;
    m.model = (unsigned short)(d[3] | d[4] << 8);
    if (!IsAirPods(m.model)) return false;
    // The sending pod names itself first, then the other one.
    const bool fromLeft = d[5] & 0x20;
    const int own = Percent(d[6] & 15), other = Percent(d[6] >> 4);
    const bool ownCharging = d[7] & 0x10, otherCharging = d[7] & 0x20;
    if (HasOneBattery(m.model)) {  // the unused half reads 0
        m.left = m.right = own >= 0 ? own : other;
        m.leftCharging = m.rightCharging = own >= 0 ? ownCharging : otherCharging;
    } else {
        m.left = fromLeft ? own : other;
        m.right = fromLeft ? other : own;
        m.leftCharging = fromLeft ? ownCharging : otherCharging;
        m.rightCharging = fromLeft ? otherCharging : ownCharging;
    }
    out = m;
    return true;
}

void PodFinder::Hear(uint64_t address, int dbm, const PodMessage& m, uint64_t nowMs) {
    if (dbm == kNoSignalValue) return;
    for (auto it = sources_.begin(); it != sources_.end();)
        it = it->second.at + kHeardMs < nowMs ? sources_.erase(it) : std::next(it);
    Source& s = sources_[address];
    s.dbm = s.count ? s.dbm + (dbm - s.dbm) / 4 : dbm;  // single values jump by 10 dB
    s.last = m;
    s.at = nowMs;
    s.count++;
}

PodFinder::Answer PodFinder::Find(unsigned short model, uint64_t nowMs) {
    std::vector<const Source*> near;
    const Source* best = nullptr;
    int heard = 0;
    for (const auto& e : sources_) {
        const Source& s = e.second;
        if (SameModel(s.last.model) != SameModel(model) || s.at + kHeardMs < nowMs) continue;
        heard++;
        // One lone broadcast is too little to judge the distance by.
        if (s.count < 2 || s.dbm < kFarthest || (s.last.left < 0 && s.last.right < 0)) continue;
        near.push_back(&s);
        if (!best || s.dbm > best->dbm) best = &s;
    }
    Answer a;
    bool unclear = false;
    for (const Source* s : near) unclear |= best->dbm - s->dbm < kClearlyCloser && !CouldBeOnePair(best->last, s->last);
    if (best && !unclear) {
        a.known = true;
        a.levels = best->last;
        a.ageSec = (int)((nowMs - best->at) / 1000);
        a.why = L"AirPods broadcast, " + std::to_wstring((int)best->dbm) + L" dBm, senders heard: " + std::to_wstring(heard);
        good_[model] = { a.levels, best->at };
        return a;
    }
    a.why = unclear ? L"another pair is about as close" : heard ? L"AirPods broadcast too weak or empty" : L"no AirPods broadcast heard";
    auto g = good_.find(model);
    if (g != good_.end() && g->second.at + kKeepMs >= nowMs) {
        a.known = true;
        a.levels = g->second.levels;
        a.ageSec = (int)((nowMs - g->second.at) / 1000);
        a.why += L", showing the last level";
    }
    return a;
}

void PodFinder::Clear() { sources_.clear(); good_.clear(); }
