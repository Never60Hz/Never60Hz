#include <initguid.h>
#include "inventory.h"
#include "winprops.h"

#include <mmdeviceapi.h>
#include <propsys.h>

#include <algorithm>
#include <map>

bool LogitechConfirmedWired(const PollContext& ctx, USHORT pid);  // upstream/drivers/logitech.cpp

namespace {

const PROPERTYKEY kEndpointName = { { 0xA45C254E, 0xDF1C, 0x4EFD, { 0x80, 0x20, 0x67, 0xD1, 0x46, 0xA8, 0x50, 0xE0 } }, 14 };
const PROPERTYKEY kDeviceName = { { 0x026E516E, 0xB814, 0x414B, { 0x83, 0xCD, 0x85, 0x6D, 0x6F, 0xEF, 0x48, 0x22 } }, 2 };
const PROPERTYKEY kFormFactor = { { 0x1DA5D803, 0xD492, 0x4EDD, { 0x8C, 0x23, 0xE0, 0xC0, 0xFF, 0xEE, 0x7F, 0x0E } }, 0 };
const PROPERTYKEY kInstance = { { 0xB3F8FA53, 0x0004, 0x438E, { 0x90, 0x03, 0x51, 0xA4, 0x6E, 0x13, 0x9B, 0xFC } }, 2 };

std::wstring Text(IPropertyStore* ps, const PROPERTYKEY& key) {
    PROPVARIANT v;
    PropVariantInit(&v);
    std::wstring s;
    if (SUCCEEDED(ps->GetValue(key, &v)) && v.vt == VT_LPWSTR && v.pwszVal) s = v.pwszVal;
    PropVariantClear(&v);
    return s;
}

std::vector<AudioFacts> ActiveOutputs() {
    std::vector<AudioFacts> out;
    IMMDeviceEnumerator* en = nullptr;
    if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, __uuidof(IMMDeviceEnumerator), (void**)&en))) return out;
    IMMDeviceCollection* list = nullptr;
    if (SUCCEEDED(en->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &list))) {
        UINT n = 0;
        list->GetCount(&n);
        for (UINT i = 0; i < n; i++) {
            IMMDevice* dev = nullptr;
            IPropertyStore* ps = nullptr;
            if (FAILED(list->Item(i, &dev))) continue;
            if (SUCCEEDED(dev->OpenPropertyStore(STGM_READ, &ps))) {
                AudioFacts f;
                f.endpoint = Text(ps, kEndpointName);
                f.device = Text(ps, kDeviceName);
                f.instance = Text(ps, kInstance);
                PROPVARIANT v;
                PropVariantInit(&v);
                if (SUCCEEDED(ps->GetValue(kFormFactor, &v)) && v.vt == VT_UI4) f.formFactor = v.ulVal;
                PropVariantClear(&v);
                std::wstring low = Lower(f.instance);
                size_t p = low.find(L"vid_"), q = low.find(L"pid_");
                if (p != std::wstring::npos && q != std::wstring::npos) {
                    f.vid = (USHORT)wcstoul(low.c_str() + p + 4, nullptr, 16);
                    f.pid = (USHORT)wcstoul(low.c_str() + q + 4, nullptr, 16);
                }
                out.push_back(f);
                ps->Release();
            }
            dev->Release();
        }
        list->Release();
    }
    en->Release();
    return out;
}

}  // namespace

std::vector<Present> FindUnread(const PollContext& ctx, const std::set<USHORT>& unfinishedVids, std::vector<std::wstring>& notes) {
    std::vector<Present> out;
    std::set<std::wstring> readContainers = ctx.btContainers;  // physical devices already listed
    for (const auto& c : ctx.colls)
        if (ctx.IsClaimed(c.vid, c.pid)) readContainers.insert(HidContainer(c.path));
    readContainers.erase(L"");
    readContainers.erase(L"{00000000-0000-0000-FFFF-FFFFFFFFFFFF}");  // "part of this PC"

    static std::map<USHORT, bool> logiWired;  // asked once per product: the answer does not change
    std::set<std::pair<USHORT, USHORT>> done;
    for (const auto& c : ctx.colls) {
        if (c.page() != 1 || c.usage() != 2 || ctx.IsClaimed(c.vid, c.pid) || unfinishedVids.count(c.vid)) continue;
        if (!done.insert({ c.vid, c.pid }).second) continue;
        if (readContainers.count(HidContainer(c.path))) continue;
        MouseFacts f;
        f.vid = c.vid;
        f.pid = c.pid;
        HidNode node = LookUpHid(c.path);
        f.usb = node.bus == HidNode::Usb;
        if (!f.usb) continue;
        int lowest = 1 << 30;
        for (const auto& o : ctx.colls) {
            if (o.vid != c.vid || o.pid != c.pid) continue;
            f.digitizer |= o.page() == 0x0D;
            f.keyboard |= o.page() == 1 && o.usage() == 6;
            f.vendorPage |= o.page() >= 0xFF00;
            if (o.iface < lowest) {
                int proto = LookUpHid(o.path).bootProtocol;
                if (proto) { lowest = o.iface; f.firstBootProtocol = proto; }
            }
            if (f.product.empty()) f.product = HidProduct(o);
        }
        if (f.product.empty()) f.product = node.usbName;
        f.knownToReader = ctx.lookedUp.count({ c.vid, c.pid }) != 0;
        if (c.vid == 0x046D && f.knownToReader && Lower(f.product).find(L"receiver") == std::wstring::npos) {
            bool& wired = logiWired[c.pid];
            if (!wired) wired = LogitechConfirmedWired(ctx, c.pid);
            f.noBatteryFeature = wired;
        }
        Present p;
        MouseVerdict v = JudgeMouse(f, p);
        if (v == MouseVerdict::Silent)
            notes.push_back((f.product.empty() ? L"Receiver" : f.product) + L" (" + Hex4(f.vid) + L":" + Hex4(f.pid) + L"): plugged in, nothing behind it answers yet");
        if (v == MouseVerdict::List) out.push_back(p);
    }

    std::set<std::wstring> keys;
    for (AudioFacts& f : ActiveOutputs()) {
        if (f.vid && (ctx.IsClaimed(f.vid, f.pid) || unfinishedVids.count(f.vid))) continue;
        f.knownToReader = ctx.lookedUp.count({ f.vid, f.pid }) != 0;
        Present p;
        bool silent = false;
        bool list = JudgeAudio(f, p, silent);
        std::wstring id = Hex4(f.vid) + L":" + Hex4(f.pid);
        if (silent && keys.insert(id).second) notes.push_back(f.device + L" (" + id + L"): plugged in, but the headset does not answer (switched off?)");
        if (list && keys.insert(p.key).second) out.push_back(p);
    }
    return out;
}
