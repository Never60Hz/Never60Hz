#pragma once
// Windows device-tree lookups shared by the Bluetooth and inventory passes.
#include <string>
#include <vector>

#include "upstream/drivers/drivers.h"

struct HidNode {
    enum Bus { Other, Usb, Bluetooth } bus = Other;
    std::wstring usbName;        // the name the USB device reports for itself
    std::wstring interfaceId;    // instance id of the USB interface the collection sits on
    int bootProtocol = 0;        // 1 = keyboard, 2 = mouse, 0 = neither / unknown
};
HidNode LookUpHid(const std::wstring& path);
std::wstring Lower(std::wstring s);
bool HasAny(const std::wstring& lowered, std::initializer_list<const wchar_t*> words);
