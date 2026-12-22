// Needs tests/fake_ghub.py on port 9010.
#include "../src/ghub.h"
#include "check.h"
int main() {
    std::wstring err;
    auto l = ReadGHub(err);
    printf("%d devices, error '%ls'\n", (int)l.size(), err.c_str());
    CHECK(l.size() == 2);
    if (l.size() == 2) {
        CHECK(l[0].name == L"PRO 2 LIGHTSPEED" && !l[0].headset && l[0].percent == 64 && l[0].charging);
        CHECK(l[1].headset && l[1].percent == 12 && !l[1].charging);
    }
    DONE();
}
