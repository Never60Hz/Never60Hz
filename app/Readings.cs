// Plain data passed from the readers to the row builder.
using System;
using System.Collections.Generic;

namespace PCMonitor
{
    public class DisplayReading
    {
        public string Key, Name, Connector, GdiName, Adapter;
        public bool Active, Primary;
        public double Hz, MaxHz;                 // MaxHz is for the resolution in use
        public int Width, Height, X, Y;
        public List<int> Choices = new List<int>();   // refresh rates offered at this resolution
        public bool? Hdr;                        // null = the display has no HDR or it can't be read
        public bool? Gsync;                      // null = can't be read (no NVIDIA card, or not a G-Sync display)
        public bool? Motherboard;                // plugged into the motherboard on a PC with a graphics card, null = can't tell
    }

    public class ChipReading
    {
        public string Key, Name;
        public bool IsGpu;
        public double? Temp, Load;
        public double Max;                       // official or cautious max temperature
        public string MaxSource = "";
    }

    public class FanReading
    {
        public string Key, Name, ChipKey;        // ChipKey: the graphics card it belongs to, null for motherboard fans
        public double Rpm;
        public bool Stopped;                     // was spinning since the app started, and has now stayed at 0
    }

    public class RamReading
    {
        public double UsedGb, TotalGb;
        public int Speed;                        // MT/s, 0 = unknown
        public string Kind = "", Layout = "";
        public double? Temp;                     // hottest stick
        public bool TempOn;                      // temperatures are switched on, so a missing one is worth saying
    }

    public class NetReading
    {
        public bool Connected, Offline, Checking;
        public string Name = "", Adapter = "", Link = "", Verdict = "";
        public double DownMbps, UpMbps;
        public double[] Down = { }, Up = { };    // the last 30 seconds, a point every half second
        public DateTime OfflineSince;
        public DateTime? LastDrop;
        public int LastDropMinutes;
    }

    public class DeviceReading
    {
        public string Key, Name, Kind, Connection, Status, Diagnostic;
        public int? Percent;
        public bool Pods;                        // AirPods: a level for each side, Percent is the lower one
        public int? Left, Right;
        public bool LeftCharging, RightCharging;
        public bool Charging;
        public DateTime? ReadAt;
    }

    public class Snapshot
    {
        public DateTime Time;
        public bool DisplaysOk;
        public List<DisplayReading> Displays = new List<DisplayReading>();
        public List<ChipReading> Chips = new List<ChipReading>();
        public List<FanReading> Fans = new List<FanReading>();
        public RamReading Ram;
        public SensorState Sensors;              // whether case fans could be read for this snapshot
        public string Diagnostics = "";
    }

    public enum RowKind { Display, Chip, Fan, Ram, Net, Device }

    public class Row
    {
        public RowKind Kind;
        public string Key, Group, Name, DefaultName, Subtitle = "", Value = "", Detail = "", Color = "grey";
        public string Short, CompactValue;
        public string Link;                      // clickable text at the end of the detail line
        public bool Wired;                       // confirmed wired device: hidden unless switched on
        public bool Pulse;                       // waiting for the person to confirm
        public double Bar = -1;
        public string BarLabel;
        public string Tip;
        public string Warning;                   // yellow line of its own under the row, with Confirm
        public double[] Down, Up;                // the network graph, or null for none
    }
}
