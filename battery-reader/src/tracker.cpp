#include "tracker.h"

#include <algorithm>
#include <cstdio>

namespace {
constexpr int kHeadsetMisses = 2;  // a headset may miss this many polls before it counts as switched off
}

std::vector<Reading> Tracker::Update(const std::vector<Seen>& seen, const std::set<UsbId>& present,
                                     const std::set<unsigned short>& unfinishedVids, time_t now) {
    std::vector<Reading> out;
    std::set<std::wstring> handled;
    for (const Seen& s : seen) {
        if (!handled.insert(s.key).second) continue;
        auto it = known_.find(s.key);
        if (!s.connected) {
            if (it == known_.end()) continue;  // never read: a receiver with nothing switched on behind it
            if (s.headset) {                   // a headset that is off is not there
                known_.erase(it);
                continue;
            }
            Reading r = it->second.last;
            r.status = Status::Asleep;
            r.charging = false;
            r.diagnostic = L"asleep, switched off or out of range";
            it->second.misses = 0;
            out.push_back(r);
            continue;
        }
        Reading r;
        r.key = s.key;
        r.name = s.name;
        r.headset = s.headset;
        r.conn = s.conn;
        r.diagnostic = s.diagnostic;
        r.charging = s.charging && !s.asleep;
        if (s.percent >= 0 && !s.asleep) {
            r.status = Status::Ok;
            r.percent = std::min(s.percent, 100);
            r.readAt = now - s.ageSec;
            Known& k = known_[s.key];
            k.last = r;
            k.via = s.via;
            k.misses = 0;
        } else {
            r.status = s.asleep ? Status::Asleep : Status::Ok;  // Ok without a level: awake, but it gave none
            if (it != known_.end()) {
                r.percent = it->second.last.percent;
                r.readAt = it->second.last.readAt;
                it->second.misses = 0;
            }
        }
        out.push_back(r);
    }
    // Devices read before that said nothing this time.
    for (auto it = known_.begin(); it != known_.end();) {
        Known& k = it->second;
        if (handled.count(it->first)) { ++it; continue; }
        bool unfinished = false, plugged = !k.via.empty();
        for (const UsbId& id : k.via) {
            unfinished |= unfinishedVids.count(id.vid) != 0;
            plugged &= present.count(id) != 0;
        }
        if (unfinished && plugged) {
            out.push_back(k.last);
            ++it;
            continue;
        }
        if (!plugged || (k.last.headset && ++k.misses > kHeadsetMisses)) {
            it = known_.erase(it);
            continue;
        }
        Reading r = k.last;
        if (!r.headset) {
            r.status = Status::Asleep;
            r.charging = false;
            r.diagnostic = L"no answer: asleep, switched off or out of range";
        } else {
            r.diagnostic = L"no answer this time, showing the last reading";
        }
        out.push_back(r);
        ++it;
    }
    std::stable_sort(out.begin(), out.end(), [](const Reading& a, const Reading& b) {
        return a.headset != b.headset ? !a.headset : a.key < b.key;
    });
    return out;
}

void Tracker::Forget(const std::wstring& prefix) {
    for (auto it = known_.begin(); it != known_.end();)
        it = it->first.rfind(prefix, 0) == 0 ? known_.erase(it) : std::next(it);
}

void SetPods(Reading& r, const std::vector<std::pair<int, bool>>& b, time_t readAt) {
    r.status = Status::Ok;
    r.charging = true;
    for (const auto& x : b) {
        if (x.first < 0) continue;
        r.percent = r.percent < 0 ? x.first : std::min(r.percent, x.first);
        r.charging &= x.second;
    }
    if (r.percent < 0) { r.charging = false; return; }  // shown as N/A
    r.readAt = readAt;
    if (b.size() < 2) return;
    r.pods = true;
    r.left = b[0].first; r.leftCharging = b[0].second;
    r.right = b[1].first; r.rightCharging = b[1].second;
}

std::string Utf8(const std::wstring& w) {
    std::string o;
    for (size_t i = 0; i < w.size(); i++) {
        unsigned c = (unsigned)w[i] & (sizeof(wchar_t) == 2 ? 0xFFFFu : 0x1FFFFFu);
        if (c >= 0xD800 && c < 0xE000) {
            unsigned d = i + 1 < w.size() ? (unsigned)w[i + 1] : 0;
            if (c < 0xDC00 && d >= 0xDC00 && d < 0xE000) { c = 0x10000 + ((c - 0xD800) << 10) + (d - 0xDC00); i++; }
            else c = 0xFFFD;
        }
        if (c < 0x80) o += (char)c;
        else if (c < 0x800) { o += (char)(0xC0 | c >> 6); o += (char)(0x80 | (c & 63)); }
        else if (c < 0x10000) { o += (char)(0xE0 | c >> 12); o += (char)(0x80 | (c >> 6 & 63)); o += (char)(0x80 | (c & 63)); }
        else { o += (char)(0xF0 | c >> 18); o += (char)(0x80 | (c >> 12 & 63)); o += (char)(0x80 | (c >> 6 & 63)); o += (char)(0x80 | (c & 63)); }
    }
    return o;
}

namespace {
std::string Quote(const std::wstring& w) {
    std::string o = "\"";
    for (unsigned char c : Utf8(w)) {
        if (c == '"' || c == '\\') { o += '\\'; o += (char)c; }
        else if (c < 0x20 || c == 0x7F) { char b[8]; snprintf(b, sizeof(b), "\\u%04x", c); o += b; }
        else o += (char)c;
    }
    return o + "\"";
}
std::string Iso(time_t t) {
    if (!t) return "null";
    tm g{};
#ifdef _WIN32
    gmtime_s(&g, &t);
#else
    gmtime_r(&t, &g);
#endif
    char b[40];
    strftime(b, sizeof(b), "\"%Y-%m-%dT%H:%M:%SZ\"", &g);
    return b;
}
}  // namespace

std::string ToJson(const std::vector<Reading>& devices, const std::vector<std::wstring>& notes) {
    static const char* conn[] = { "unknown", "wireless", "wired", "bluetooth" };
    static const char* status[] = { "ok", "asleep", "unsupported", "not_applicable" };
    std::string o = "{\"v\":1,\"devices\":[";
    for (size_t i = 0; i < devices.size(); i++) {
        const Reading& r = devices[i];
        if (i) o += ',';
        o += "{\"key\":" + Quote(r.key) + ",\"name\":" + Quote(r.name);
        o += ",\"kind\":\"" + std::string(r.headset ? "headset" : "mouse") + "\"";
        o += ",\"connection\":\"" + std::string(conn[(int)r.conn]) + "\"";
        o += ",\"percent\":" + (r.percent < 0 ? std::string("null") : std::to_string(r.percent));
        o += std::string(",\"charging\":") + (r.charging ? "true" : "false");
        if (r.pods) {
            for (bool left : { true, false }) {
                const int pct = left ? r.left : r.right;
                const std::string side = left ? "left" : "right";
                o += ",\"" + side + "\":" + (pct < 0 ? std::string("null") : std::to_string(pct));
                o += ",\"" + side + "Charging\":" + ((left ? r.leftCharging : r.rightCharging) ? "true" : "false");
            }
        }
        o += ",\"status\":\"" + std::string(status[(int)r.status]) + "\"";
        o += ",\"readAt\":" + Iso(r.readAt);
        o += ",\"diagnostic\":" + Quote(r.diagnostic) + "}";
    }
    o += "],\"notes\":[";
    for (size_t i = 0; i < notes.size(); i++) o += (i ? "," : "") + Quote(notes[i]);
    return o + "]}";
}
