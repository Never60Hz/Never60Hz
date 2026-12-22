// Graphics cards, their fans, and processor use, read with LibreHardwareMonitor (MPL-2.0). Reads only, without admin rights.
// Processor temperature needs admin rights, so it comes from SensorClient.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace PCMonitor
{
    public class HardwareReader : IDisposable
    {
        Computer computer;
        string problems = "";
        readonly Dictionary<string, KeyValuePair<double, string>> maxCache = new Dictionary<string, KeyValuePair<double, string>>();
        public readonly FanTracker Fans = new FanTracker();

        void Open()
        {
            if (computer != null) return;
            computer = new Computer();
            computer.Open();
            // One at a time, so a part that fails on some PC doesn't take the others with it.
            Enable("Processor", () => computer.IsCpuEnabled = true);
            Enable("Graphics", () => computer.IsGpuEnabled = true);
        }

        void Enable(string part, Action on)
        {
            try { on(); }
            catch (Exception ex) { problems += "\r\n  " + part + " failed: " + ex.GetType().Name + ": " + ex.Message + " " + (ex.StackTrace ?? "").Split('\n')[0].Trim(); }
        }

        public void Read(Snapshot snap, StringBuilder log)
        {
            Open();
            log.AppendLine("LibreHardwareMonitor:" + problems);
            foreach (var hw in computer.Hardware.ToList())
            {
                try { ReadOne(hw, snap, log); }
                catch (Exception ex) { log.AppendLine("  " + hw.Name + ": " + ex.Message); }
            }
        }

        void ReadOne(IHardware hw, Snapshot snap, StringBuilder log)
        {
            bool gpu = hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd || hw.HardwareType == HardwareType.GpuIntel;
            bool cpu = hw.HardwareType == HardwareType.Cpu;
            if (!gpu && !cpu) return;
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();
            var sensors = hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors)).Where(s => s.Value.HasValue && !float.IsNaN(s.Value.Value)).ToList();
            string key = hw.Identifier.ToString();

            var c = new ChipReading { Key = key, Name = hw.Name.Trim(), IsGpu = gpu };
            var temps = sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value > 0 && s.Value < 150).ToList();
            var pick = gpu ? temps.FirstOrDefault(s => s.Name == "GPU Core") ?? temps.FirstOrDefault(s => s.Name.StartsWith("GPU")) : null;
            if (pick != null) c.Temp = pick.Value;
            var loads = sensors.Where(s => s.SensorType == SensorType.Load).ToList();
            var load = gpu ? loads.FirstOrDefault(s => s.Name == "GPU Core") ?? loads.FirstOrDefault(s => s.Name == "D3D 3D")
                           : loads.FirstOrDefault(s => s.Name == "CPU Total");
            if (load != null) c.Load = load.Value;
            var max = MaxTemp(c, hw);
            c.Max = max.Key; c.MaxSource = max.Value;
            snap.Chips.Add(c);
            log.AppendLine("  " + c.Name + " [" + key + "]: temp " + Num(pick == null ? null : pick.Value) + " (" + (pick == null ? "none" : pick.Name) + "), load " + Num(load == null ? null : load.Value)
                           + ", max " + c.Max.ToString("0", CultureInfo.InvariantCulture) + " from " + c.MaxSource);
            if (cpu) return;
            foreach (var s in sensors.Where(s => s.SensorType == SensorType.Fan))
            {
                var f = new FanReading { Key = s.Identifier.ToString(), Rpm = s.Value.Value, ChipKey = key };
                string number = Regex.Match(s.Name, @"\d+").Value;
                f.Name = ("Graphics card fan " + number).Trim();
                bool list = Fans.Track(f);
                log.AppendLine("  fan " + s.Name + " = " + Num(s.Value) + (list ? "" : " (never seen spinning, not listed)"));
                if (list) snap.Fans.Add(f);
            }
        }

        static string Num(float? v) { return v.HasValue ? v.Value.ToString("0.0", CultureInfo.InvariantCulture) : "none"; }

        // The chip's own limit where it reports one, otherwise a cautious value for its family.
        KeyValuePair<double, string> MaxTemp(ChipReading c, IHardware hw)
        {
            KeyValuePair<double, string> m;
            if (maxCache.TryGetValue(c.Key, out m)) return m;
            if (c.IsGpu)
            {
                double? v = hw.HardwareType == HardwareType.GpuNvidia ? Nvml.MaxTemp(c.Name) : null;
                m = v.HasValue ? Pair(v.Value, "NVIDIA driver") : Pair(hw.HardwareType == HardwareType.GpuNvidia ? 88 : 90, "cautious default");
            }
            else m = Pair(CpuFamilyMax(c.Name), "processor family");
            // Before the driver is ready a card can report nothing, so only keep the answer once it has a temperature.
            if (c.Temp.HasValue || !c.IsGpu) maxCache[c.Key] = m;
            return m;
        }

        static KeyValuePair<double, string> Pair(double v, string s) { return new KeyValuePair<double, string>(v, s); }

        public static double CpuFamilyMax(string name)
        {
            if (Regex.IsMatch(name, @"\b7\d{3}X3D\b")) return 89;
            if (Regex.IsMatch(name, @"Ryzen.*\b5\d{3}")) return 90;
            return 95;
        }

        public void Dispose() { try { if (computer != null) computer.Close(); } catch { } }
    }

    static class Nvml
    {
        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int Init();
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCount_v2")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int Count(out uint n);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int Handle(uint i, out IntPtr dev);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetName")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int GetName(IntPtr dev, byte[] name, uint len);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperatureThreshold")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int Threshold(IntPtr dev, int type, out uint temp);

        public static double? MaxTemp(string name)
        {
            try
            {
                uint n;
                if (Init() != 0 || Count(out n) != 0) return null;
                for (uint i = 0; i < n; i++)
                {
                    IntPtr dev; uint t; var buf = new byte[96];
                    if (Handle(i, out dev) != 0 || GetName(dev, buf, 96) != 0) continue;
                    string s = Encoding.ASCII.GetString(buf).TrimEnd('\0').Replace("NVIDIA ", "").Trim();
                    if (s.Length == 0 || name.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (Threshold(dev, 3, out t) == 0 && t >= 70 && t <= 105) return t;   // 3 = max GPU temperature
                }
            }
            catch { }
            return null;
        }
    }
}
