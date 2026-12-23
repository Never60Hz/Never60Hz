// Runs battery-reader.exe (installed next to this app) and keeps its latest answer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PCMonitor
{
    public class BatteryClient
    {
        class Line { public int v { get; set; } public List<Device> devices { get; set; } }
        class Device
        {
            public string key { get; set; } public string name { get; set; } public string kind { get; set; } public string connection { get; set; }
            public int? percent { get; set; } public bool charging { get; set; } public string status { get; set; } public string readAt { get; set; } public string diagnostic { get; set; }
            public int? left { get; set; } public int? right { get; set; } public bool leftCharging { get; set; } public bool rightCharging { get; set; }   // AirPods only
        }

        const int PollSeconds = 30, StaleSeconds = 120;
        readonly string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "battery-reader.exe");
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly object sync = new object();
        List<DeviceReading> latest = new List<DeviceReading>();
        DateTime latestAt;
        string note = "not started", lastLine = "none";
        Process process;

        public List<DeviceReading> Latest
        {
            get { lock (sync) return (DateTime.UtcNow - latestAt).TotalSeconds > StaleSeconds ? new List<DeviceReading>() : latest; }
        }

        public string Diagnostics
        {
            get
            {
                lock (sync)
                    return "Mouse and headset: " + note + string.Concat(latest.Select(d => "\r\n  " + d.Name + " [" + d.Kind + ", " + d.Connection + ", " + d.Status + "] " + d.Percent + " " + d.Diagnostic)) + "\r\n  last answer: " + lastLine;
            }
        }

        public void Start()
        {
            if (!File.Exists(exe)) { note = "battery-reader.exe is not installed"; return; }
            new Thread(Loop) { IsBackground = true }.Start();
        }

        public void Stop()
        {
            stop.Set();
            // The reader ends by itself once its input closes.
            try { var p = process; if (p != null && !p.HasExited) p.StandardInput.Close(); } catch { }
        }

        void Loop()
        {
            int wait = 2;
            while (!stop.WaitOne(0))
            {
                var began = DateTime.UtcNow;
                try { RunOnce(); } catch (Exception ex) { lock (sync) note = ex.Message; }
                if ((DateTime.UtcNow - began).TotalMinutes > 5) wait = 2;
                if (stop.WaitOne(wait * 1000)) return;
                wait = Math.Min(wait * 2, 300);
            }
        }

        void RunOnce()
        {
            var info = new ProcessStartInfo(exe, "--watch " + PollSeconds)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
            };
            using (var p = Process.Start(info))
            {
                process = p;
                if (stop.WaitOne(0)) p.StandardInput.Close();
                lock (sync) note = "running";
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    lock (sync) lastLine = line;
                    try { var list = Parse(line); lock (sync) { latest = list; latestAt = DateTime.UtcNow; } }
                    catch (Exception ex) { lock (sync) note = "unreadable line: " + ex.Message; }
                }
                p.WaitForExit(2000);
                lock (sync) note = "stopped" + (p.HasExited ? " with code " + p.ExitCode : "");
                process = null;
            }
        }

        static int? Level(int? percent) { return percent >= 0 && percent <= 100 ? percent : null; }

        public static List<DeviceReading> Parse(string json)
        {
            var line = new JavaScriptSerializer().Deserialize<Line>(json);
            if (line == null || line.v != 1) throw new Exception("unknown format");
            var list = new List<DeviceReading>();
            foreach (var d in line.devices ?? new List<Device>())
            {
                if (d == null || string.IsNullOrEmpty(d.key) || string.IsNullOrWhiteSpace(d.name)) continue;
                DateTime t;
                bool timed = DateTime.TryParse(d.readAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t);
                list.Add(new DeviceReading
                {
                    Key = "device:" + d.key, Name = d.name.Trim(), Kind = d.kind, Connection = d.connection, Status = d.status, Charging = d.charging, Diagnostic = d.diagnostic,
                    Percent = Level(d.percent), Pods = Level(d.left).HasValue || Level(d.right).HasValue, Left = Level(d.left), Right = Level(d.right), LeftCharging = d.leftCharging, RightCharging = d.rightCharging,
                    ReadAt = timed ? t : (DateTime?)null
                });
            }
            return list;
        }
    }
}
