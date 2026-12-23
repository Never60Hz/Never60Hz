// Reads everything on background threads, so the window never waits for a sensor.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCMonitor
{
    public interface ISource
    {
        Snapshot Latest { get; }
        NetReading Net { get; }
        List<DeviceReading> Devices { get; }
        SensorState Sensors { get; }
        string Diagnostics { get; }
        void StartSensors();
        void Configure(Profile p);
        void Start();
        void Stop();
    }

    public class Sampler : ISource
    {
        readonly NetworkReader net = new NetworkReader();
        readonly SensorClient sensors = new SensorClient();
        readonly BatteryClient battery = new BatteryClient();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly bool admin;
        volatile Snapshot latest;
        volatile bool running;
        volatile int pollMs = 2500;
        Thread thread;

        public Sampler(bool admin) { this.admin = admin; }

        public Snapshot Latest { get { return latest; } }
        public NetReading Net { get { return net.Latest; } }
        public SensorState Sensors { get { return sensors.State; } }
        public void StartSensors() { sensors.Start(); wake.Set(); }
        public List<DeviceReading> Devices { get { return battery.Latest; } }

        public string Diagnostics
        {
            get
            {
                var s = latest;
                return Redact(AppInfo.Name + " " + Updates.Version + "  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\nWindows " + Environment.OSVersion.Version + ", admin: " + (admin ? "yes" : "no")
                     + "\r\n" + (s == null ? "No readings yet" : s.Diagnostics) + sensors.Diagnostics + "\r\n" + net.Diagnostics + "\r\n" + battery.Diagnostics + "\r\n", Environment.MachineName, Environment.UserName);
            }
        }

        // The PC name and the person's account name never belong in text that gets pasted somewhere.
        public static string Redact(string text, params string[] names)
        {
            foreach (var n in names)
                if (!string.IsNullOrWhiteSpace(n) && n.Length > 1) text = Regex.Replace(text, @"(?<!\w)" + Regex.Escape(n) + @"(?!\w)", "(hidden)", RegexOptions.IgnoreCase);
            return text;
        }

        public void Configure(Profile p)
        {
            bool sooner = (int)(p.PollSeconds * 1000) != pollMs;
            pollMs = (int)(p.PollSeconds * 1000);
            net.PingCheck = p.PingCheck; net.SetFastMs((int)(p.NetSeconds * 1000));
            if (sooner) wake.Set();
        }

        public void Start()
        {
            running = true;
            net.Start(); battery.Start();
            thread = new Thread(Loop) { IsBackground = true };
            thread.Start();
        }

        public void Stop()
        {
            running = false; wake.Set();
            net.Stop(); battery.Stop(); sensors.Stop();
            if (thread != null) thread.Join(3000);
        }

        void Loop()
        {
            using (var hardware = new HardwareReader())
            {
                var memory = new MemoryReader(); var ports = new PortReader();
                while (running)
                {
                    var snap = new Snapshot(); var log = new StringBuilder();
                    Try("Displays", log, () =>
                    {
                        snap.Displays = DisplayReader.Read();
                        snap.DisplaysOk = true;
                        foreach (var d in snap.Displays)
                        {
                            if (d.Active) d.Gsync = Nvapi.Gsync(d.GdiName);
                            log.AppendLine("Display: " + d.Name + " [" + d.Connector + "] " + (d.Active ? d.Width + "x" + d.Height + " @ " + d.Hz.ToString("0.00") + " (max " + d.MaxHz + ") HDR=" + Say(d.Hdr) + " G-Sync=" + Say(d.Gsync) : "off") + " " + d.Key);
                        }
                    });
                    Try("Ports", log, () => ports.Read(snap.Displays, log));
                    Try("Hardware", log, () => hardware.Read(snap, log));
                    Try("Memory", log, () => { snap.Ram = memory.Read(log); });
                    Try("Temperature reader", log, () =>
                    {
                        snap.Sensors = sensors.State;
                        var extra = sensors.Latest;
                        if (extra != null) { snap.Sensors = SensorState.On; extra.AddTo(snap, hardware.Fans); }
                    });
                    snap.Diagnostics = log.ToString();
                    snap.Time = DateTime.UtcNow;
                    latest = snap;
                    if (running) wake.WaitOne(pollMs);
                }
            }
        }

        static string Say(bool? b) { return b.HasValue ? (b.Value ? "on" : "off") : "unknown"; }

        static void Try(string what, StringBuilder log, Action a)
        {
            try { a(); } catch (Exception ex) { log.AppendLine(what + " failed: " + ex.GetType().Name + ": " + ex.Message); }
        }
    }
}
