#pragma once
// Listens for AirPods broadcasts through Windows' own Bluetooth LE watcher. It only receives: passive scanning
// sends nothing, not even a scan request.
#include <set>

#include "airpods.h"

// Listens while `models` (the connected AirPods) is not empty, and stops when it is. Waits a few seconds after
// it starts, so there is something to report the first time.
void ListenForAirPods(const std::set<unsigned short>& models);
PodFinder::Answer FindAirPods(unsigned short model);
