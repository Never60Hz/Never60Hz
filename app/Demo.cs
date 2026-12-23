// Made-up readings for screenshots and for trying the look without the hardware: Never60Hz.exe --demo
using System;
using System.Linq;
using System.Collections.Generic;

namespace PCMonitor
{
    public class DemoSource : ISource
    {
        readonly Random rnd = new Random(7);
        readonly DateTime start = DateTime.UtcNow;
        public bool Frozen, NoFans, WrongPort;

        public Snapshot Latest
        {
            get
            {
                double t = (DateTime.UtcNow - start).TotalSeconds;
                var s = new Snapshot { Time = Frozen ? start.AddMinutes(-5) : DateTime.UtcNow, DisplaysOk = true, Sensors = State };
                s.Displays.Add(new DisplayReading { Key = "d1", Name = "Main monitor", Connector = "DisplayPort", Active = true, Primary = true, Hz = 165, MaxHz = 165, Width = 2560, Height = 1440, Choices = { 165, 120, 60 }, Hdr = true, Gsync = true });
                s.Displays.Add(new DisplayReading { Key = "d2", Name = "Second monitor", Connector = "HDMI", Active = true, Hz = WrongPort ? 100 : 60, MaxHz = 100, Width = 1920, Height = 1080, Choices = { 100, 75, 60 }, Motherboard = WrongPort });
                s.Displays.Add(new DisplayReading { Key = "d3", Name = "Living room TV", Connector = "HDMI" });
                s.Chips.Add(new ChipReading { Key = "g1", Name = "NVIDIA GeForce RTX 3070", IsGpu = true, Temp = 61 + 2 * Math.Sin(t / 7), Load = 74 + 6 * Math.Sin(t / 3), Max = 90 });
                s.Chips.Add(new ChipReading { Key = "g2", Name = "Intel(R) UHD Graphics 770", IsGpu = true, Temp = 44, Load = 3, Max = 90 });
                s.Chips.Add(new ChipReading { Key = "c1", Name = "Intel(R) Core(TM) i5-13600K", Temp = 66, Load = 31, Max = 100 });
                s.Fans.Add(new FanReading { Key = "f1", Name = "Graphics card fan 1", ChipKey = "g1", Rpm = 1420 });
                s.Fans.Add(new FanReading { Key = "f2", Name = "Case fan 1", Rpm = 0, Stopped = true });
                s.Fans.Add(new FanReading { Key = "f3", Name = "Case fan 2", Rpm = 910 });
                s.Ram = new RamReading { UsedGb = 9.2, TotalGb = 15.8, Speed = 5600, TempOn = true, Kind = "DDR5", Layout = "2\u00d78 GB", Temp = 47 };
                if (State != SensorState.On)
                {
                    s.Chips[2].Temp = null; s.Ram.Temp = null; s.Ram.TempOn = false; s.Fans.RemoveAll(f => f.ChipKey == null);
                }
                if (NoFans) s.Fans.Clear();
                return s;
            }
        }
        // Made-up traffic with a download in it, so the graph has a shape.
        double[] Curve(double height, double seed)
        {
            double now = Frozen ? 40 : Math.Floor((DateTime.Now - DateTime.Today).TotalSeconds * 2);
            return Enumerable.Range(0, NetHistory.Points).Select(i =>
            {
                double t = now + i, wave = Math.Sin(t / 9 + seed);
                return height * (wave > 0 ? 0.35 + 0.5 * wave + 0.12 * Math.Sin(t * 1.7) : 0.03 + 0.02 * Math.Sin(t * 2.3));
            }).ToArray();
        }
        public NetReading Net { get { return new NetReading { Connected = true, Name = "Ethernet", Adapter = "Ethernet adapter", Link = "1 Gbps link", DownMbps = 40 + rnd.NextDouble() * 60, UpMbps = 4 + rnd.NextDouble() * 3, Down = Curve(95, 0), Up = Curve(22, 1.5) }; } }
        public List<DeviceReading> Devices
        {
            get
            {
                return new List<DeviceReading>
                {
                    new DeviceReading { Key = "m1", Name = "Example wireless mouse", Kind = "mouse", Connection = "wireless", Percent = 38, Status = "ok" },
                    new DeviceReading { Key = "h1", Name = "Example headset", Kind = "headset", Connection = "wireless", Percent = 81, Status = "asleep", ReadAt = DateTime.UtcNow.AddHours(-1) },
                    new DeviceReading { Key = "m2", Name = "Example wired mouse", Kind = "mouse", Connection = "wired", Status = "not_applicable" },
                    new DeviceReading { Key = "h2", Name = "Another headset", Kind = "headset", Connection = "wireless", Status = "unsupported" },
                    new DeviceReading { Key = "h3", Name = "Example AirPods", Kind = "headset", Connection = "bluetooth", Status = "ok", Pods = true, Percent = 80, Left = 90, Right = 80 }
                };
            }
        }
        public SensorState State = SensorState.On;
        public SensorState Sensors { get { return State; } }
        public void StartSensors() { State = SensorState.On; }
        public string Diagnostics { get { return "Demo readings"; } }
        public void Configure(Profile p) { }
        public void Start() { }
        public void Stop() { }
    }
}
