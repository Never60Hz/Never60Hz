// Reads processor temperature, RAM temperature and motherboard fan speeds, which Windows only allows with admin rights.
// The app starts it through the normal Windows permission prompt, only after the person says yes.
//
// It only sends readings, one line of text every two seconds, over a local pipe that the app opened.
// It accepts no commands, writes no files, uses no network, and ends as soon as the app does.
using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using LibreHardwareMonitor.Hardware;

namespace PCMonitor.Sensors
{
    static class Program
    {
        const int EveryMs = 2000;
        static readonly string[] CpuSensors = { "Core (Tctl/Tdie)", "Tctl/Tdie", "Core (Tdie)", "CPU Package", "Core (Tctl)", "Tdie", "Tctl", "Core Average", "Core Max", "CCD1 (Tdie)" };
        static string problems = "";

        static int Main(string[] args)
        {
            if (args.Length != 1 || !Regex.IsMatch(args[0], @"^Never60Hz\.[0-9a-f]{32}$")) return 2;
            // Identification: the other end may see who connected, but can never act with these admin rights.
            using (var pipe = new NamedPipeClientStream(".", args[0], PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification))
            {
                try { pipe.Connect(10000); } catch { return 1; }
                var computer = new Computer();
                computer.Open();
                Enable("Processor", () => computer.IsCpuEnabled = true);
                Enable("RAM", () => computer.IsMemoryEnabled = true);
                Enable("Motherboard", () => computer.IsMotherboardEnabled = true);
                var json = new JavaScriptSerializer();
                try
                {
                    while (true)
                    {
                        var line = Encoding.UTF8.GetBytes(json.Serialize(Read(computer)) + "\n");
                        pipe.Write(line, 0, line.Length);      // fails once the app has closed, which ends this program
                        Thread.Sleep(EveryMs);
                    }
                }
                catch (System.IO.IOException) { }
                finally { try { computer.Close(); } catch { } }
                return 0;
            }
        }

        // One at a time, so a part that fails on some PC doesn't take the others with it.
        static void Enable(string part, Action on)
        {
            try { on(); } catch (Exception ex) { problems += part + " failed: " + ex.GetType().Name + ": " + ex.Message + ". "; }
        }

        static object Read(Computer computer)
        {
            var chips = new List<object>(); var fans = new List<object>(); double? ram = null; string failed = "";
            foreach (var hw in computer.Hardware.ToList())
            {
                try
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();
                    var sensors = hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors)).Where(s => s.Value.HasValue && !float.IsNaN(s.Value.Value)).ToList();
                    var temps = sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value > 0 && s.Value < 150).ToList();
                    if (hw.HardwareType == HardwareType.Cpu)
                    {
                        var pick = CpuSensors.Select(n => temps.FirstOrDefault(s => s.Name == n)).FirstOrDefault(s => s != null);
                        if (pick != null) chips.Add(new { key = hw.Identifier.ToString(), temp = Math.Round(pick.Value.Value, 1), max = IntelMax(sensors), sensor = pick.Name });
                    }
                    else if (hw.HardwareType == HardwareType.Memory)
                        foreach (var s in temps.Where(s => s.Name.StartsWith("DIMM") && s.Value < 120)) ram = Math.Max(ram ?? 0, Math.Round(s.Value.Value, 1));
                    else if (hw.HardwareType == HardwareType.Motherboard)
                        foreach (var s in sensors.Where(s => s.SensorType == SensorType.Fan)) fans.Add(new { key = s.Identifier.ToString(), name = s.Name, rpm = Math.Round(s.Value.Value) });
                }
                catch (Exception ex) { failed += hw.Name + ": " + ex.Message + ". "; }
            }
            return new { v = 1, chips, ram, fans, notes = problems + failed };
        }

        // Intel reports the distance to its limit next to each core temperature. 0 = not reported.
        static double IntelMax(List<ISensor> sensors)
        {
            var dist = sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.EndsWith("Distance to TjMax"));
            var core = dist == null ? null : sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name == dist.Name.Replace(" Distance to TjMax", ""));
            double max = core == null ? 0 : Math.Round((double)(dist.Value.Value + core.Value.Value));
            return max >= 70 && max <= 115 ? max : 0;
        }
    }
}
