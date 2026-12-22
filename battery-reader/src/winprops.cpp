#include <initguid.h>
#include "winprops.h"

#include <cfgmgr32.h>
#include <devpkey.h>
#include <setupapi.h>

#include <cwctype>

std::wstring Lower(std::wstring s) {
    for (auto& ch : s) ch = (wchar_t)towlower(ch);
    return s;
}

bool HasAny(const std::wstring& s, std::initializer_list<const wchar_t*> words) {
    for (const wchar_t* w : words)
        if (s.find(w) != std::wstring::npos) return true;
    return false;
}

namespace {

// Opens the device behind a HID interface path and hands its node to `use`.
template <class Use>
void WithNode(const std::wstring& path, Use use) {
    HDEVINFO di = SetupDiCreateDeviceInfoList(nullptr, nullptr);
    if (di == INVALID_HANDLE_VALUE) return;
    SP_DEVICE_INTERFACE_DATA ifd{};
    ifd.cbSize = sizeof(ifd);
    SP_DEVINFO_DATA dd{};
    dd.cbSize = sizeof(dd);
    if (SetupDiOpenDeviceInterfaceW(di, path.c_str(), 0, &ifd)) {
        SetupDiGetDeviceInterfaceDetailW(di, &ifd, nullptr, 0, nullptr, &dd);  // fails for size, fills dd
        if (dd.DevInst) use(di, dd);
    }
    SetupDiDestroyDeviceInfoList(di);
}

std::wstring NodeString(DEVINST node, const DEVPROPKEY& key, bool wholeList = false) {
    DEVPROPTYPE t;
    wchar_t buf[1024] = {};
    ULONG size = sizeof(buf) - 2 * sizeof(wchar_t);
    if (CM_Get_DevNode_PropertyW(node, &key, &t, (PBYTE)buf, &size, 0) != CR_SUCCESS) return L"";
    if (t == DEVPROP_TYPE_STRING_LIST && wholeList) {
        std::wstring all;
        for (const wchar_t* p = buf; *p; p += wcslen(p) + 1) all += std::wstring(p) + L"\n";
        return all;
    }
    return t == DEVPROP_TYPE_STRING || t == DEVPROP_TYPE_STRING_LIST ? buf : L"";
}

}  // namespace

std::wstring HidContainer(const std::wstring& path) {
    std::wstring result;
    WithNode(path, [&](HDEVINFO di, SP_DEVINFO_DATA& dd) {
        GUID g{};
        DEVPROPTYPE t;
        if (SetupDiGetDevicePropertyW(di, &dd, &DEVPKEY_Device_ContainerId, &t, (PBYTE)&g, sizeof(g), nullptr, 0) && t == DEVPROP_TYPE_GUID) {
            wchar_t buf[64];
            StringFromGUID2(g, buf, 64);
            result = buf;
        }
    });
    return result;
}

HidNode LookUpHid(const std::wstring& path) {
    HidNode n;
    WithNode(path, [&](HDEVINFO, SP_DEVINFO_DATA& dd) {
        DEVINST node = dd.DevInst;
        for (int depth = 0; depth < 8; depth++) {
            DEVINST parent = 0;
            wchar_t id[512];
            if (CM_Get_Parent(&parent, node, 0) != CR_SUCCESS || CM_Get_Device_IDW(parent, id, 512, 0) != CR_SUCCESS) return;
            node = parent;
            std::wstring inst = Lower(id);
            if (inst.rfind(L"bth", 0) == 0) { n.bus = HidNode::Bluetooth; return; }
            if (inst.rfind(L"usb\\vid_", 0) != 0) continue;
            n.bus = HidNode::Usb;
            if (n.interfaceId.empty()) {
                n.interfaceId = inst;
                std::wstring compat = Lower(NodeString(node, DEVPKEY_Device_CompatibleIds, true));
                if (compat.find(L"class_03&subclass_01&prot_02") != std::wstring::npos) n.bootProtocol = 2;
                else if (compat.find(L"class_03&subclass_01&prot_01") != std::wstring::npos) n.bootProtocol = 1;
            }
            if (inst.find(L"&mi_") == std::wstring::npos) {  // the whole device, not one interface of it
                n.usbName = NodeString(node, DEVPKEY_Device_BusReportedDeviceDesc);
                return;
            }
        }
    });
    return n;
}
