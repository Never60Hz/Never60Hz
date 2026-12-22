#include "../src/tracker.h"
#include "check.h"

static Seen Mouse(int pct, bool asleep = false) {
    Seen s;
    s.key = L"m"; s.name = L"Logitech PRO 2 LIGHTSPEED"; s.percent = pct; s.asleep = asleep;
    s.via = { { 0x046D, 0xC54D } };
    return s;
}
static Seen Headset(int pct) { Seen s = Mouse(pct); s.key = L"h"; s.name = L"Headset"; s.headset = true; s.via = { { 0x1038, 0x2202 } }; return s; }

int main() {
    const std::set<UsbId> both = { { 0x046D, 0xC54D }, { 0x1038, 0x2202 } };
    {   // nothing found -> empty list
        Tracker t;
        CHECK(ToJson(t.Update({}, {}, {}, 1000), {}) == "{\"v\":1,\"devices\":[],\"notes\":[]}");
    }
    {   // reading, sleep (driver silent), wake, unplug
        Tracker t;
        auto l = t.Update({ Mouse(87) }, both, {}, 1000);
        CHECK(l.size() == 1 && l[0].status == Status::Ok && l[0].percent == 87 && l[0].readAt == 1000);
        l = t.Update({}, both, {}, 1030);
        CHECK(l.size() == 1 && l[0].status == Status::Asleep && l[0].percent == 87 && l[0].readAt == 1000);
        l = t.Update({ Mouse(-1, true) }, both, {}, 1060);
        CHECK(l.size() == 1 && l[0].status == Status::Asleep && l[0].percent == 87 && l[0].readAt == 1000);
        l = t.Update({ Mouse(86) }, both, {}, 1090);
        CHECK(l[0].status == Status::Ok && l[0].percent == 86 && l[0].readAt == 1090);
        CHECK(t.Update({}, {}, {}, 1120).empty());
        CHECK(t.Update({}, both, {}, 1150).empty());  // forgotten after unplugging
    }
    {   // asleep since the start: no level yet; a receiver that says "off" is not listed
        Tracker t;
        auto l = t.Update({ Mouse(-1, true) }, both, {}, 5);
        CHECK(l.size() == 1 && l[0].percent == -1 && l[0].readAt == 0);
        Seen off = Headset(-1); off.connected = false;
        Tracker u;
        CHECK(u.Update({ off }, both, {}, 5).empty());
    }
    {   // headset: switched off -> gone at once; silent -> kept for two polls
        Tracker t;
        t.Update({ Headset(50) }, both, {}, 10);
        Seen off = Headset(-1); off.connected = false;
        CHECK(t.Update({ off }, both, {}, 40).empty());
        t.Update({ Headset(50) }, both, {}, 70);
        CHECK(t.Update({}, both, {}, 100).size() == 1);
        CHECK(t.Update({}, both, {}, 130).size() == 1);
        CHECK(t.Update({}, both, {}, 160).empty());
    }
    {   // a slow driver keeps the state; an unplugged device still goes
        Tracker t;
        t.Update({ Mouse(40) }, both, {}, 10);
        auto l = t.Update({}, both, { 0x046D }, 40);
        CHECK(l.size() == 1 && l[0].status == Status::Ok && l[0].percent == 40);
        CHECK(t.Update({}, {}, { 0x046D }, 70).empty());
    }
    {   // cached reading keeps its real age; duplicate keys collapse; Forget
        Tracker t;
        Seen s = Mouse(30); s.ageSec = 100;
        auto l = t.Update({ s, Mouse(31) }, both, {}, 1000);
        CHECK(l.size() == 1 && l[0].percent == 30 && l[0].readAt == 900);
        t.Forget(L"m");
        CHECK(t.Update({}, both, {}, 1030).empty());
    }
    Reading r;
    r.key = L"k\"\\\n"; r.name = L"\x00DC\x4E2D"; r.percent = 5; r.status = Status::Ok; r.conn = Conn::Wireless; r.readAt = 86400;
    CHECK(ToJson({ r }, { L"n" }) ==
          "{\"v\":1,\"devices\":[{\"key\":\"k\\\"\\\\\\u000a\",\"name\":\"\xC3\x9C\xE4\xB8\xAD\",\"kind\":\"mouse\",\"connection\":\"wireless\","
          "\"percent\":5,\"charging\":false,\"status\":\"ok\",\"readAt\":\"1970-01-02T00:00:00Z\",\"diagnostic\":\"\"}],\"notes\":[\"n\"]}");
    DONE();
}
