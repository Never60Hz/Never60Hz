#!/bin/sh
# Builds and runs every test under wine, a few at a time. Run it through "make test".
cd "$(dirname "$0")/.." || exit 1
CXX=x86_64-w64-mingw32-g++-win32
F="-std=c++17 -O1 -static -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00 -Wno-missing-field-initializers"
D=src/upstream/drivers
O=build/tests
mkdir -p build/tests
# A clean environment: wine 9 can crash at start on unusual inherited variables.
W="env -i PATH=$PATH HOME=$HOME WINEDEBUG=-all WINEPREFIX=$PWD/build/wine wine"
[ -d build/wine/drive_c ] || $W wineboot -i >/dev/null 2>&1
one() { # name, sources...
    n=$1; shift
    if $CXX $F "$@" -o $O/$n.exe -lhid -lsetupapi -lcfgmgr32 -lole32 -lwinhttp -luuid -lruntimeobject >$O/$n.log 2>&1 && timeout 60 $W $O/$n.exe >>$O/$n.log 2>&1
    then echo "pass  $n"; else echo "FAIL  $n"; tail -5 $O/$n.log; fi
}
up() { t=$1; shift; s=""; for d in "$@"; do s="$s $D/$d.cpp"; done; one "$t" tests/upstream/${t}_test.cpp $s; }
program() {
# The program itself. Wine has no mice or headsets to offer, so the real one prints an empty list; the
# simulated one is the same code on tests/fake_hid.cpp.
E=bin/battery-reader.exe
one_line='{"v":1,"devices":[],"notes":[]}'
say() { if [ "$1" = 0 ]; then echo "pass  $2"; else echo "FAIL  $2"; fi; }
$W $E --once 2>$O/exe.log | tr -d '\r' >$O/once.txt; [ "$(cat $O/once.txt)" = "$one_line" ]; say $? "exe --once"
$W $E --bad >/dev/null 2>&1; [ $? = 2 ]; say $? "exe usage"
$CXX $F -municode $(ls src/*.cpp $D/*.cpp) tests/fake_hid.cpp tests/helpers.cpp -o $O/sim.exe -lhid -lsetupapi -lcfgmgr32 -lole32 -lwinhttp -luuid -lruntimeobject >$O/sim.log 2>&1 &
S=$!
s=$(date +%s); sleep 8 | timeout 40 $W $E --watch 5 >$O/watch.txt 2>/dev/null; d=$(($(date +%s) - s))
[ "$(grep -c devices $O/watch.txt)" -ge 2 ] && [ $d -lt 20 ]; say $? "exe --watch stops when stdin closes (closed at 8 s, ended at $d s)"
wait $S
sleep 14 | timeout 40 $W $O/sim.exe --watch 5 >$O/sim.txt 2>>$O/sim.log; python3 -I tests/check_e2e.py $O/sim.txt 2>>$O/sim.log
r=$?; say $r "simulated devices, end to end"; [ $r = 0 ] || { tail -5 $O/sim.log; cat $O/sim.txt; }
}
program >$O/program.txt 2>&1 &
P=$!
(
one tracker tests/tracker_test.cpp src/tracker.cpp &
one airpods tests/airpods_test.cpp src/airpods.cpp src/tracker.cpp &
one judge tests/judge_test.cpp src/judge.cpp src/winprops.cpp src/upstream/hid.cpp &
one logitech tests/logitech_test.cpp $D/logitech.cpp tests/helpers.cpp &
(python3 -I tests/fake_ghub.py >/dev/null 2>$O/server.log & sleep 1; one ghub tests/ghub_test.cpp src/ghub.cpp) &
wait
up astro_driver astro & up corsair_bragi_driver corsair & up hyperx_cloud_flight_s_driver hyperx & up hyperx_dart_driver hyperx &
wait
up hyperx_haste_driver hyperx & up hyperx_stinger2_driver hyperx & up hyperx_stinger_driver hyperx & up logitech_c534_wake logitech &
wait
up logitech_centurion_driver logitech_centurion & up logitech_g735_driver logitech_g735 & up razer_barracuda_chroma razer_headset & one razer tests/razer_test.cpp $D/razer.cpp tests/helpers.cpp &
wait
up rog_omni_driver rog & up steelseries_driver steelseries steelseries_elite & up steelseries_mouse steelseries &
wait
) >$O/summary.txt
wait $P
cat $O/program.txt >>$O/summary.txt
cat $O/summary.txt

! grep -q FAIL $O/summary.txt
