// tests/airpods/*.txt are broadcasts recorded near real AirPods 4, from AirPodsDesktop's Tests/Fixtures
// (GPL-3.0-or-later). In both, the owner's pair is the strong sender at 90 % on both sides. The three single
// packets below are recordings from its tests too. Everything else is made up.
#include "../src/airpods.h"
#include "../src/tracker.h"
#include "check.h"

#include <algorithm>
#include <cstring>

typedef std::vector<uint8_t> Bytes;

static Bytes Packet(unsigned short model, bool fromLeft, int left, int right, int chargeBits = 0) {  // levels in steps, 15 = unknown
    Bytes b(27, 0);
    b[0] = 0x07; b[1] = 0x19; b[2] = 1; b[3] = model & 255; b[4] = model >> 8;
    b[5] = fromLeft ? 0x2B : 0x0B;
    b[6] = fromLeft ? right << 4 | left : left << 4 | right;
    b[7] = 0x0F | chargeBits << 4;
    return b;
}
static PodMessage Parse(const Bytes& b) { PodMessage m; CHECK(ParsePodMessage(b.data(), b.size(), m)); return m; }
static void Say(PodFinder& f, uint64_t who, int dbm, const Bytes& b, uint64_t from, int times = 4) {
    for (int i = 0; i < times; i++) f.Hear(who, dbm, Parse(b), from + i * 500);
}
static bool Is(const PodFinder::Answer& a, int left, int right) { return a.known && a.levels.left == left && a.levels.right == right; }

static void Replay(const char* file) {
    FILE* f = fopen(file, "r");
    CHECK(f != nullptr);
    if (!f) return;
    PodFinder finder;
    int ms, source, left, right, box, flags, dbm, lines = 0;
    char side;
    while (fscanf(f, "ms=%d source=%d side=%c left=%d right=%d case=%d flags=%d rssi=%d\n", &ms, &source, &side, &left, &right, &box, &flags, &dbm) == 8) {
        finder.Hear(source, dbm, Parse(Packet(0x201B, side == 'L', left, right)), 100000 + ms);
        lines++;
        if (ms < 5000) continue;  // the program listens this long before it first asks
        CHECK(Is(finder.Find(0x201B, 100000 + ms), 90, 90));
    }
    fclose(f);
    CHECK(lines >= 48);
}

int main() {
    // product number from Windows
    CHECK(AppleModel(L"BTHENUM\\{0000110b-0000-1000-8000-00805f9b34fb}_VID&0001004C_PID&2014\\7&1A2B&0&AABBCCDDEEFF_C00000000") == 0x2014);
    CHECK(AppleModel(L"BTHENUM\\{0000111e-0000-1000-8000-00805f9b34fb}_VID&000205ac_PID&200e\\7&1") == 0x200E);
    CHECK(AppleModel(L"BTHENUM\\{0000110b-0000-1000-8000-00805f9b34fb}_VID&0001009E_PID&2014\\7&1") == 0);  // another maker
    CHECK(AppleModel(L"BTHENUM\\DEV_AABBCCDDEEFF\\7&1") == 0 && AppleModel(L"") == 0);
    CHECK(IsAirPods(0x2014) && !IsAirPods(0x2006) && !IsAirPods(0));

    // recorded packets
    PodMessage m = Parse({ 7,0x19,1,0x30,0x20,0x35,0xAA,0xBA,0x32,0,5, 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 });  // AirPods 5, both charging
    CHECK(m.model == 0x2030 && m.left == 100 && m.right == 100 && m.leftCharging && m.rightCharging);
    m = Parse({ 7,0x19,1,0x30,0x20,0x55,0xAA,0xBA,0x32,0,5, 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 });
    CHECK(m.left == 100 && m.right == 100);
    m = Parse({ 7,0x19,1,0x0A,0x20,0x22,0x04,0x80,1,0x0F,0x45, 0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 });  // Max at 40 %, unused half 0
    CHECK(m.left == 40 && m.right == 40 && HasOneBattery(m.model));

    // either pod can be the sender
    m = Parse(Packet(0x2014, true, 8, 3, 1));
    CHECK(m.left == 80 && m.right == 30 && m.leftCharging && !m.rightCharging);
    m = Parse(Packet(0x2014, false, 8, 3, 1));
    CHECK(m.left == 80 && m.right == 30 && !m.leftCharging && m.rightCharging);
    m = Parse(Packet(0x2014, true, 0, 15));
    CHECK(m.left == 0 && m.right == -1);

    // everything else Apple devices broadcast, damaged packets, other models
    Bytes good = Packet(0x2014, true, 8, 8), b = good;
    CHECK(!ParsePodMessage(b.data(), 0, m) && !ParsePodMessage(b.data(), 26, m));
    b.push_back(0); CHECK(!ParsePodMessage(b.data(), b.size(), m));
    b = good; b[0] = 0x10; CHECK(!ParsePodMessage(b.data(), b.size(), m));
    b = good; b[1] = 0x18; CHECK(!ParsePodMessage(b.data(), b.size(), m));
    b = good; b[2] = 0x00; CHECK(!ParsePodMessage(b.data(), b.size(), m));  // being paired: another layout
    b = good; b[3] = 0x06; CHECK(!ParsePodMessage(b.data(), b.size(), m));  // Beats Solo 3

    Replay("tests/airpods/AirPods4AncConflictingBattery.txt");
    Replay("tests/airpods/AirPods4AncThreeSources.txt");

    {   // nothing heard; one lone broadcast; the wrong model; too far away
        PodFinder f;
        CHECK(!f.Find(0x2014, 0).known);
        Say(f, 1, -50, good, 0, 1); CHECK(!f.Find(0x2014, 1000).known);
        Say(f, 2, -50, Packet(0x200E, true, 5, 5), 0); CHECK(!f.Find(0x2014, 3000).known);
        Say(f, 3, -88, good, 0); CHECK(!f.Find(0x2014, 3000).known);
        Say(f, 4, -127, good, 0); CHECK(!f.Find(0x2014, 3000).known);  // no signal value
    }
    {   // a neighbour's pair: ignored when clearly farther, N/A when about as close, whichever is the stronger one
        PodFinder far, close, closer, half;
        for (PodFinder* f : { &far, &close, &closer, &half }) Say(*f, 1, -55, good, 0);
        Say(far, 2, -70, Packet(0x2014, true, 3, 2), 0);     CHECK(Is(far.Find(0x2014, 3000), 80, 80));
        Say(close, 2, -60, Packet(0x2014, true, 3, 2), 0);   CHECK(!close.Find(0x2014, 3000).known);
        Say(closer, 2, -50, Packet(0x2014, true, 3, 2), 0);  CHECK(!closer.Find(0x2014, 3000).known);
        Say(half, 2, -58, Packet(0x2014, true, 8, 2), 0);    CHECK(!half.Find(0x2014, 3000).known);  // one side differs
    }
    {   // both pods of one pair send: the same levels, or a step apart
        PodFinder f;
        Say(f, 1, -55, Packet(0x2014, true, 8, 7), 0);
        Say(f, 2, -58, Packet(0x2014, false, 7, 7), 0);
        CHECK(Is(f.Find(0x2014, 3000), 80, 70));
    }
    {   // two senders that each know one side could be two people: N/A
        PodFinder f;
        Say(f, 1, -55, Packet(0x2014, true, 8, 15), 0);
        CHECK(Is(f.Find(0x2014, 3000), 80, -1));
        PodFinder g;
        Say(g, 1, -55, Packet(0x2014, true, 8, 15), 0);
        Say(g, 2, -57, Packet(0x2014, false, 15, 2), 0);
        CHECK(!g.Find(0x2014, 3000).known);
    }
    {   // a new address takes over; the last level is kept for five minutes, then N/A
        PodFinder f;
        Say(f, 1, -55, good, 0);
        Say(f, 9, -54, Packet(0x2014, true, 7, 8), 40000);
        CHECK(Is(f.Find(0x2014, 42000), 70, 80));
        PodFinder::Answer a = f.Find(0x2014, 42000 + 200000);
        CHECK(Is(a, 70, 80) && a.ageSec == 200);
        CHECK(!f.Find(0x2014, 42000 + 301000).known);
        f.Clear(); CHECK(!f.Find(0x2014, 42000).known);
    }
    {   // colors of one model with their own number
        PodFinder f;
        Say(f, 1, -55, Packet(0x2036, true, 8, 8), 0);
        CHECK(f.Find(0x2030, 3000).known);
    }
    {   // what the app gets
        Reading r;
        r.key = L"k"; r.name = L"AirPods"; r.headset = true; r.conn = Conn::Bluetooth;
        Reading both = r, one = r, none = r;
        SetPods(both, { { 80, true }, { 70, false } }, 60);
        CHECK(both.percent == 70 && !both.charging && both.readAt == 60);
        CHECK(ToJson({ both }, {}).find("\"charging\":false,\"left\":80,\"leftCharging\":true,\"right\":70,\"rightCharging\":false,\"status\":\"ok\"") != std::string::npos);
        SetPods(one, { { -1, false }, { 40, true } }, 60);
        CHECK(one.percent == 40 && one.charging && ToJson({ one }, {}).find("\"left\":null") != std::string::npos);
        SetPods(none, { { -1, false }, { -1, false } }, 60);
        CHECK(none.status == Status::Ok && none.percent == -1 && !none.charging && !none.pods && none.readAt == 0);
        Reading max = r;
        SetPods(max, { { 40, false } }, 60);
        CHECK(max.percent == 40 && !max.pods);
    }
    DONE();
}
