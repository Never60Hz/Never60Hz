#include "airpods_radio.h"
#include "ble_watcher.h"

#include <roapi.h>
#include <winstring.h>

#include <cstdio>
#include <mutex>

namespace {

constexpr DWORD kFirstListenMs = 5000;
const IID kAgile = { 0x94EA2B94, 0xE9CC, 0x49E0, { 0xC0, 0xFF, 0xEE, 0x64, 0xCA, 0x8F, 0x5B, 0x90 } };  // IAgileObject

std::mutex g_lock;
PodFinder g_finder;

// Releases a COM pointer at the end of its scope.
template <class T>
struct Ref {
    T* p = nullptr;
    ~Ref() { if (p) p->Release(); }
    T* operator->() const { return p; }
};

// Lives as long as the program, so it needs no count of its own. Windows calls it on a thread of its own.
struct Handler final : ble::IReceivedHandler {
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** out) override {
        const bool mine = IsEqualGUID(id, IID_IUnknown) || IsEqualGUID(id, ble::kReceivedHandler) || IsEqualGUID(id, kAgile);
        *out = mine ? this : nullptr;
        return mine ? S_OK : E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return 2; }
    ULONG STDMETHODCALLTYPE Release() override { return 1; }
    HRESULT STDMETHODCALLTYPE Invoke(IInspectable*, ble::IReceivedArgs* args) override {
        UINT64 address = 0;
        int dbm = 0;
        PodMessage m;
        if (args && ble::ReadBroadcast(args, address, dbm, m)) {
            std::lock_guard<std::mutex> hold(g_lock);
            g_finder.Hear(address, dbm, m, GetTickCount64());
        }
        return S_OK;
    }
} g_handler;

ble::IWatcher* g_watcher = nullptr;
INT64 g_token = 0;
HRESULT g_error = S_OK;

void StopWatcher() {
    if (!g_watcher) return;
    g_watcher->remove_Received(g_token);
    g_watcher->Stop();
    g_watcher->Release();
    g_watcher = nullptr;
}

HRESULT StartWatcher() {
    static const wchar_t name[] = L"Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher";
    HSTRING_HEADER header;
    HSTRING text = nullptr;
    HRESULT hr = WindowsCreateStringReference(name, ARRAYSIZE(name) - 1, &header, &text);
    Ref<IInspectable> object;
    if (SUCCEEDED(hr)) hr = RoActivateInstance(text, &object.p);
    if (SUCCEEDED(hr)) hr = object->QueryInterface(ble::kWatcher, (void**)&g_watcher);
    if (FAILED(hr)) return hr;
    hr = g_watcher->put_ScanningMode(0);
    if (SUCCEEDED(hr)) hr = g_watcher->add_Received(&g_handler, &g_token);
    if (SUCCEEDED(hr)) hr = g_watcher->Start();
    if (FAILED(hr)) StopWatcher();
    return hr;
}

}  // namespace

bool ble::ReadBroadcast(IReceivedArgs* args, UINT64& address, int& dbm, PodMessage& message) {
    INT16 strength = 0;
    Ref<IAdvertisement> advertisement;
    Ref<IManufacturerDataList> list;
    UINT32 count = 0;
    if (FAILED(args->get_Advertisement(&advertisement.p)) || !advertisement.p) return false;
    if (FAILED(advertisement->GetManufacturerDataByCompanyId(0x004C, &list.p)) || !list.p || FAILED(list->get_Size(&count))) return false;
    for (UINT32 i = 0; i < count; i++) {
        Ref<IManufacturerData> data;
        Ref<IBuffer> buffer;
        Ref<IBufferBytes> access;
        UINT32 size = 0;
        BYTE* bytes = nullptr;
        if (FAILED(list->GetAt(i, &data.p)) || !data.p || FAILED(data->get_Data(&buffer.p)) || !buffer.p) continue;
        if (FAILED(buffer->get_Length(&size)) || FAILED(buffer->QueryInterface(kBufferBytes, (void**)&access.p)) || FAILED(access->Buffer(&bytes)) || !bytes) continue;
        if (!ParsePodMessage(bytes, size, message)) continue;
        if (FAILED(args->get_RawSignalStrengthInDBm(&strength)) || FAILED(args->get_BluetoothAddress(&address))) return false;
        dbm = strength;
        return true;
    }
    return false;
}

void ListenForAirPods(const std::set<unsigned short>& models) {
    if (models.empty()) {
        if (g_watcher) {
            StopWatcher();
            std::lock_guard<std::mutex> hold(g_lock);
            g_finder.Clear();
        }
        return;
    }
    int status = 0;
    if (g_watcher && SUCCEEDED(g_watcher->get_Status(&status)) && status == 1) return;
    StopWatcher();  // Windows ended it: Bluetooth was switched off or the PC slept
    g_error = StartWatcher();
    if (SUCCEEDED(g_error)) Sleep(kFirstListenMs);
}

PodFinder::Answer FindAirPods(unsigned short model) {
    std::lock_guard<std::mutex> hold(g_lock);
    PodFinder::Answer a = g_finder.Find(model, GetTickCount64());
    if (FAILED(g_error)) {
        wchar_t code[48];
        swprintf(code, 48, L", listening failed (0x%08lX)", (unsigned long)g_error);
        a.why += code;
    }
    return a;
}
