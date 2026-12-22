// RAM use and speed, read from Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace PCMonitor
{
    public class MemoryReader
    {
        [StructLayout(LayoutKind.Sequential)]
        class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)), dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        bool infoRead; string kind = "", layout = "", error; int speed;

        // The speed is set when the PC starts, so once is enough.
        void ReadModules()
        {
            infoRead = true;
            try
            {
                var sizes = new List<double>(); int type = 0;
                using (var q = new ManagementObjectSearcher("SELECT Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                foreach (ManagementObject m in q.Get())
                {
                    sizes.Add(Convert.ToDouble(m["Capacity"] ?? 0) / 1073741824.0);
                    int sp = Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0);
                    if (sp == 0) sp = Convert.ToInt32(m["Speed"] ?? 0);
                    if (sp > 0 && (speed == 0 || sp < speed)) speed = sp;
                    type = Convert.ToInt32(m["SMBIOSMemoryType"] ?? 0);
                }
                kind = type == 34 || type == 35 ? "DDR5" : type == 26 || type == 30 ? "DDR4" : type == 24 ? "DDR3" : "";
                // Some PCs report the clock (2400 MHz) in place of the transfer rate (4800 MT/s).
                if ((kind == "DDR5" && speed > 0 && speed < 4000) || (kind == "DDR4" && speed > 0 && speed < 1600)) speed *= 2;
                if (sizes.Count > 0)
                    layout = sizes.All(x => Math.Abs(x - sizes[0]) < 0.5) ? sizes.Count + "\u00d7" + sizes[0].ToString("0", CultureInfo.InvariantCulture) + " GB" : sizes.Count + " sticks";
            }
            catch (Exception ex) { error = ex.Message; }
        }

        public RamReading Read(StringBuilder log)
        {
            if (!infoRead) ReadModules();
            var ms = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(ms)) throw new Exception("Windows did not return the RAM use");
            var r = new RamReading
            {
                TotalGb = ms.ullTotalPhys / 1073741824.0, UsedGb = (ms.ullTotalPhys - ms.ullAvailPhys) / 1073741824.0,
                Speed = speed, Kind = kind, Layout = layout
            };
            log.AppendLine("Memory: " + kind + " " + layout + " " + speed + " MT/s" + (error == null ? "" : " (" + error + ")"));
            return r;
        }
    }
}
