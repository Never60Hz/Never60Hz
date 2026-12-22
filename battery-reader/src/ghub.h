#pragma once
#include <string>
#include <vector>
struct GHubDevice { std::wstring id, name; bool headset = false; int percent = -1; bool charging = false; };
// Asks Logitech G HUB (when it runs) for its battery readings, over its local WebSocket on port 9010.
std::vector<GHubDevice> ReadGHub(std::wstring& error);
