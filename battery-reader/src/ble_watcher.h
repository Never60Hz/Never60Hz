#pragma once
// The few Windows Runtime interfaces needed to receive Bluetooth LE broadcasts. The MinGW version used for the
// build has no windows.devices.bluetooth.advertisement.h yet. Method order and ids as in Microsoft's
// Windows.Devices.Bluetooth.Advertisement; methods that aren't called have no parameters here.
#include <windows.h>
#include <inspectable.h>

#include "airpods.h"

namespace ble {

struct IBufferBytes : IUnknown {  // IBufferByteAccess
    virtual HRESULT STDMETHODCALLTYPE Buffer(BYTE** value) = 0;
};
struct IBuffer : IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_Capacity(UINT32* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Length(UINT32* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Length(UINT32 value) = 0;
};
struct IManufacturerData : IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_CompanyId(UINT16* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_CompanyId(UINT16 value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Data(IBuffer** value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Data(IBuffer* value) = 0;
};
struct IManufacturerDataList : IInspectable {  // IVectorView<BluetoothLEManufacturerData>
    virtual HRESULT STDMETHODCALLTYPE GetAt(UINT32 index, IManufacturerData** value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Size(UINT32* value) = 0;
    virtual void STDMETHODCALLTYPE IndexOf() = 0;
    virtual void STDMETHODCALLTYPE GetMany() = 0;
};
struct IAdvertisement : IInspectable {
    virtual void STDMETHODCALLTYPE get_Flags() = 0;
    virtual void STDMETHODCALLTYPE put_Flags() = 0;
    virtual void STDMETHODCALLTYPE get_LocalName() = 0;
    virtual void STDMETHODCALLTYPE put_LocalName() = 0;
    virtual void STDMETHODCALLTYPE get_ServiceUuids() = 0;
    virtual void STDMETHODCALLTYPE get_ManufacturerData() = 0;
    virtual void STDMETHODCALLTYPE get_DataSections() = 0;
    virtual HRESULT STDMETHODCALLTYPE GetManufacturerDataByCompanyId(UINT16 id, IManufacturerDataList** value) = 0;
    virtual void STDMETHODCALLTYPE GetSectionsByType() = 0;
};
struct IReceivedArgs : IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_RawSignalStrengthInDBm(INT16* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_BluetoothAddress(UINT64* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_AdvertisementType(int* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Timestamp(INT64* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Advertisement(IAdvertisement** value) = 0;
};
struct IReceivedHandler : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE Invoke(IInspectable* watcher, IReceivedArgs* args) = 0;
};
struct IWatcher : IInspectable {
    virtual void STDMETHODCALLTYPE get_MinSamplingInterval() = 0;
    virtual void STDMETHODCALLTYPE get_MaxSamplingInterval() = 0;
    virtual void STDMETHODCALLTYPE get_MinOutOfRangeTimeout() = 0;
    virtual void STDMETHODCALLTYPE get_MaxOutOfRangeTimeout() = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Status(int* value) = 0;        // 1 started
    virtual HRESULT STDMETHODCALLTYPE get_ScanningMode(int* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_ScanningMode(int value) = 0;   // 0 passive
    virtual void STDMETHODCALLTYPE get_SignalStrengthFilter() = 0;
    virtual void STDMETHODCALLTYPE put_SignalStrengthFilter() = 0;
    virtual void STDMETHODCALLTYPE get_AdvertisementFilter() = 0;
    virtual void STDMETHODCALLTYPE put_AdvertisementFilter() = 0;
    virtual HRESULT STDMETHODCALLTYPE Start() = 0;
    virtual HRESULT STDMETHODCALLTYPE Stop() = 0;
    virtual HRESULT STDMETHODCALLTYPE add_Received(IReceivedHandler* handler, INT64* token) = 0;
    virtual HRESULT STDMETHODCALLTYPE remove_Received(INT64 token) = 0;
};

const IID kWatcher = { 0xA6AC336F, 0xF3D3, 0x4297, { 0x8D, 0x6C, 0xC8, 0x1E, 0xA6, 0x62, 0x3F, 0x40 } };
const IID kReceivedHandler = { 0x90EB4ECA, 0xD465, 0x5EA0, { 0xA6, 0x1C, 0x03, 0x3C, 0x8C, 0x5E, 0xCE, 0xF2 } };
const IID kBufferBytes = { 0x905A0FEF, 0xBC53, 0x11DF, { 0x8C, 0x49, 0x00, 0x1E, 0x4F, 0xC6, 0x86, 0xDA } };

// Reads one received broadcast. False when it isn't one of AirPods.
bool ReadBroadcast(IReceivedArgs* args, UINT64& address, int& dbm, PodMessage& message);

}  // namespace ble
