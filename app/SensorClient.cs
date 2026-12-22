// Starts Never60HzSensors.exe after the person says yes, and keeps its latest readings.
// This app never has admin rights itself. The pipe only carries readings to it.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PCMonitor
{
    public class SensorReading
    {
        public class Chip { public string key { get; set; } public double temp { get; set; } public double max { get; set; } }
        public class Fan { public string key { get; set; } public string name { get; set; } public double rpm { get; set; } }
        public int v { get; set; }
        public List<Chip> chips { get; set; } = new List<Chip>();
        public double? ram { get; set; }
        public List<Fan> fans { get; set; } = new List<Fan>();
        public string notes { get; set; }

        public static SensorReading Parse(string line)
        {
            var r = new JavaScriptSerializer().Deserialize<SensorReading>(line);
            if (r == null || r.v != 1) throw new Exception("unknown format");
            r.chips = (r.chips ?? new List<Chip>()).Where(c => c != null && c.key != null && c.temp > 0 && c.temp < 150).ToList();
            r.fans = (r.fans ?? new List<Fan>()).Where(f => f != null && f.key != null && f.name != null && f.rpm >= 0 && f.rpm < 30000).ToList();
            if (!(r.ram > 0 && r.ram < 120)) r.ram = null;
            return r;
        }

        // Adds these readings to what the app could read by itself.
        public void AddTo(Snapshot snap, FanTracker fans)
        {
            foreach (var c in chips)
            {
                var chip = snap.Chips.FirstOrDefault(x => x.Key == c.key);
                if (chip == null) continue;
                chip.Temp = c.temp;
                if (c.max >= 70 && c.max <= 115) { chip.Max = c.max; chip.MaxSource = "processor"; }
            }
            if (snap.Ram != null) { snap.Ram.Temp = ram; snap.Ram.TempOn = true; }
            foreach (var f in this.fans)
            {
                var fan = new FanReading { Key = f.key, Name = Regex.Replace(f.name, @"^Fan #", "Case fan "), Rpm = f.rpm };
                if (fans.Track(fan)) snap.Fans.Add(fan);
            }
        }
    }

    public enum SensorState { Unavailable, Off, Starting, On }

    public class SensorClient
    {
        const int StaleSeconds = 15;
        static readonly string Exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Never60HzSensors.exe");
        readonly object sync = new object();
        SensorReading latest; DateTime latestAt; string lastLine = "none", note = "off";
        volatile bool busy;
        volatile NamedPipeServerStream pipe;

        // Without the driver there is nothing to read, so the app doesn't ask.
        static bool Available { get { try { return File.Exists(Exe) && LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled; } catch { return false; } } }

        public SensorState State { get { return Latest != null ? SensorState.On : busy ? SensorState.Starting : Available ? SensorState.Off : SensorState.Unavailable; } }
        public SensorReading Latest { get { lock (sync) return (DateTime.UtcNow - latestAt).TotalSeconds > StaleSeconds ? null : latest; } }
        public string Diagnostics { get { lock (sync) return "Temperature reader: " + State + ", " + note + "\r\n  last answer: " + lastLine; } }

        public void Start()
        {
            if (busy) return;
            busy = true;
            new Thread(() => { try { Run(); } catch (Exception ex) { note = ex.Message; } finally { busy = false; lock (sync) latest = null; } }) { IsBackground = true }.Start();
        }

        public void Stop() { try { var p = pipe; if (p != null) p.Dispose(); } catch { } }

        void Run()
        {
            string name = "Never60Hz." + Guid.NewGuid().ToString("N");
            using (var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                pipe = server;
                var wait = server.BeginWaitForConnection(null, null);
                // The manifest of that program asks for admin rights, so this shows the normal Windows prompt.
                try { using (Process.Start(new ProcessStartInfo(Exe, name) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(Exe) })) { } }
                catch (Win32Exception ex) { note = ex.NativeErrorCode == 1223 ? "permission not given" : ex.Message; return; }
                if (!wait.AsyncWaitHandle.WaitOne(20000)) { note = "it did not answer"; return; }
                server.EndWaitForConnection(wait);
                note = "running";
                using (var reader = new StreamReader(server, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lock (sync) lastLine = line;
                        try { var r = SensorReading.Parse(line); lock (sync) { latest = r; latestAt = DateTime.UtcNow; } }
                        catch (Exception ex) { note = "unreadable answer: " + ex.Message; }
                    }
                }
                note = "stopped";
            }
        }
    }
}
