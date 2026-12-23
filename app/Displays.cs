// Reads every monitor Windows knows about. Queries only: nothing here changes a display setting.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace PCMonitor
{
    public static class DisplayReader
    {
        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct RATIONAL { public uint Num; public uint Den; }
        [StructLayout(LayoutKind.Sequential)] struct PATH_SOURCE { public LUID adapterId; public uint id, modeInfoIdx, statusFlags; }
        [StructLayout(LayoutKind.Sequential)]
        struct PATH_TARGET
        {
            public LUID adapterId; public uint id, modeInfoIdx, outputTechnology, rotation, scaling;
            public RATIONAL refreshRate; public uint scanLineOrdering; public int targetAvailable; public uint statusFlags;
        }
        [StructLayout(LayoutKind.Sequential)] struct PATH_INFO { public PATH_SOURCE source; public PATH_TARGET target; public uint flags; }
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        struct MODE_INFO
        {
            [FieldOffset(0)] public uint infoType;   // 1 source, 2 target
            [FieldOffset(32)] public RATIONAL vSync; // target mode
            [FieldOffset(16)] public uint srcWidth;  // source mode
            [FieldOffset(20)] public uint srcHeight;
            [FieldOffset(28)] public int srcX;
            [FieldOffset(32)] public int srcY;
        }
        [StructLayout(LayoutKind.Sequential)] struct HEADER { public uint type, size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TARGET_NAME
        {
            public HEADER h; public uint flags, outputTechnology; public ushort edidManufactureId, edidProductCodeId; public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string friendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string devicePath;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }
        [StructLayout(LayoutKind.Sequential)] struct COLOR_INFO { public HEADER h; public uint value, colorEncoding, bitsPerColor; }
        [StructLayout(LayoutKind.Sequential)] struct COLOR_INFO_2 { public HEADER h; public uint value, colorEncoding, bitsPerColor, activeColorMode; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public uint dmFields;
            public int dmPositionX, dmPositionY; public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels; public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PATH_INFO[] paths, ref uint nm, [Out] MODE_INFO[] modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME r);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME r);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOR_INFO r);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOR_INFO_2 r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DEVMODE dm);

        const uint QDC_ALL_PATHS = 1, PATH_ACTIVE = 1, NO_MODE = 0xFFFFFFFF;

        static string Connector(uint tech)
        {
            switch (tech)
            {
                case 0: return "VGA";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 10: return "DisplayPort";
                case 11: case 0x80000000: return "Built in";
                case 15: case 17: return "Wireless";
                case 16: case 18: return "USB-C";
            }
            return "Connected";
        }

        public static string AdapterId(uint low, int high) { return low + ":" + high; }

        static HEADER Head<T>(uint type, LUID adapter, uint id) { return new HEADER { type = type, size = (uint)Marshal.SizeOf(typeof(T)), adapterId = adapter, id = id }; }

        public static List<DisplayReading> Read()
        {
            PATH_INFO[] paths = null; MODE_INFO[] modes = null; uint np = 0, nm = 0;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int e = GetDisplayConfigBufferSizes(QDC_ALL_PATHS, out np, out nm);
                if (e != 0) throw new Exception("GetDisplayConfigBufferSizes error " + e);
                paths = new PATH_INFO[np]; modes = new MODE_INFO[nm];
                e = QueryDisplayConfig(QDC_ALL_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero);
                if (e == 0) break;
                if (e != 122) throw new Exception("QueryDisplayConfig error " + e);
                paths = null;
            }
            if (paths == null) throw new Exception("The display setup kept changing");

            var byTarget = new Dictionary<string, DisplayReading>();
            var list = new List<DisplayReading>();
            for (int i = 0; i < np; i++)
            {
                var p = paths[i];
                if (p.target.targetAvailable == 0) continue;
                string adapter = AdapterId(p.target.adapterId.Low, p.target.adapterId.High), target = adapter + ":" + p.target.id;
                bool active = (p.flags & PATH_ACTIVE) != 0;
                DisplayReading d;
                if (byTarget.TryGetValue(target, out d)) { if (d.Active || !active) continue; }
                else
                {
                    var n = new TARGET_NAME { h = Head<TARGET_NAME>(2, p.target.adapterId, p.target.id) };
                    bool named = DisplayConfigGetDeviceInfo(ref n) == 0;
                    d = new DisplayReading
                    {
                        Key = named && !string.IsNullOrEmpty(n.devicePath) ? n.devicePath : "display:" + p.target.id,
                        Name = named ? (n.friendlyName ?? "").Trim() : "",
                        Connector = Connector(p.target.outputTechnology), Adapter = adapter
                    };
                    byTarget[target] = d; list.Add(d);
                }
                if (active) FillActive(d, p, modes, nm);
            }
            int count = 1;
            foreach (var d in list)
            {
                if (d.Name.Length == 0) d.Name = d.Connector == "Built in" ? "Built-in display" : "Display " + count;
                count++;
            }
            return list;
        }

        static void FillActive(DisplayReading d, PATH_INFO p, MODE_INFO[] modes, uint nm)
        {
            d.Active = true;
            if (p.target.refreshRate.Den != 0) d.Hz = (double)p.target.refreshRate.Num / p.target.refreshRate.Den;
            if (p.target.modeInfoIdx != NO_MODE && p.target.modeInfoIdx < nm)
            {
                var tm = modes[p.target.modeInfoIdx];
                if (tm.infoType == 2 && tm.vSync.Den != 0 && tm.vSync.Num != 0) d.Hz = (double)tm.vSync.Num / tm.vSync.Den;
            }
            if (p.source.modeInfoIdx != NO_MODE && p.source.modeInfoIdx < nm)
            {
                var sm = modes[p.source.modeInfoIdx];
                if (sm.infoType == 1)
                {
                    d.Width = (int)sm.srcWidth; d.Height = (int)sm.srcHeight; d.X = sm.srcX; d.Y = sm.srcY;
                    d.Primary = d.X == 0 && d.Y == 0;
                }
            }
            var s = new SOURCE_NAME { h = Head<SOURCE_NAME>(1, p.source.adapterId, p.source.id) };
            if (DisplayConfigGetDeviceInfo(ref s) == 0) d.GdiName = s.gdiName;
            ReadModes(d);
            d.Hdr = ReadHdr(p.target.adapterId, p.target.id);
        }

        // The highest refresh rate Windows offers for this monitor at the resolution in use.
        static void ReadModes(DisplayReading d)
        {
            if (string.IsNullOrEmpty(d.GdiName)) return;
            var rates = new HashSet<int>();
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE)) };
            for (int i = 0; EnumDisplaySettingsW(d.GdiName, i, ref dm); i++)
            {
                bool same = (dm.dmPelsWidth == d.Width && dm.dmPelsHeight == d.Height) || (dm.dmPelsWidth == d.Height && dm.dmPelsHeight == d.Width);
                if (same && dm.dmDisplayFrequency > 1) rates.Add((int)dm.dmDisplayFrequency);
            }
            d.Choices = rates.OrderByDescending(x => x).ToList();
            d.MaxHz = d.Choices.Count > 0 ? d.Choices[0] : 0;
            // A display can run at 143.98 Hz while Windows lists 144, so only a clearly higher live rate wins.
            if (d.Hz > d.MaxHz + 1.5) d.MaxHz = Math.Round(d.Hz);
        }

        static bool? ReadHdr(LUID adapter, uint id)
        {
            // Windows 11 24H2 and newer: tells HDR apart from the wide-color SDR mode.
            var two = new COLOR_INFO_2 { h = Head<COLOR_INFO_2>(15, adapter, id) };
            if (DisplayConfigGetDeviceInfo(ref two) == 0)
            {
                bool supported = (two.value & 0x10) != 0;          // highDynamicRangeSupported
                return supported ? two.activeColorMode == 2 : (bool?)null;   // 0 SDR, 1 WCG, 2 HDR
            }
            var one = new COLOR_INFO { h = Head<COLOR_INFO>(9, adapter, id) };
            if (DisplayConfigGetDeviceInfo(ref one) == 0 && (one.value & 1) != 0) return (one.value & 2) != 0;
            return null;
        }
    }

    // G-Sync state from the NVIDIA driver. Function ids are from NVIDIA's public nvapi_interface.h (MIT).
    public static class Nvapi
    {
        [StructLayout(LayoutKind.Sequential)] struct VRR_INFO { public uint version, flags, r0, r1, r2, r3; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] delegate int DisplayId([MarshalAs(UnmanagedType.LPStr)] string name, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int VrrInfo(uint id, ref VRR_INFO info);
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr Query(uint id);

        static bool tried; static DisplayId displayId; static VrrInfo vrrInfo;

        static T Get<T>(uint id) where T : class
        {
            IntPtr p = Query(id);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static bool? Gsync(string gdiName)
        {
            try
            {
                if (!tried)
                {
                    tried = true;
                    var init = Get<Init>(0x0150e828);
                    if (init != null && init() == 0) { displayId = Get<DisplayId>(0xae457190); vrrInfo = Get<VrrInfo>(0xdf8fda57); }
                }
                if (displayId == null || vrrInfo == null || string.IsNullOrEmpty(gdiName)) return null;
                uint id;
                if (displayId(gdiName, out id) != 0) return null;
                var v = new VRR_INFO { version = (uint)Marshal.SizeOf(typeof(VRR_INFO)) | (1u << 16) };
                if (vrrInfo(id, ref v) != 0) return null;
                bool enabled = (v.flags & 1) != 0, possible = (v.flags & 2) != 0, requested = (v.flags & 4) != 0, inMode = (v.flags & 16) != 0;
                if (!possible && !enabled && !requested && !inMode) return null;
                return enabled || requested || inMode;
            }
            catch { return null; }    // no NVIDIA driver on this PC
        }
    }
}
