// Turns readings plus the person's settings into the rows on screen. Pure logic: no Windows calls.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCMonitor
{
    public static class RowBuilder
    {
        public const string Displays = "Displays", Temps = "Graphics and processor", Fans = "Fans", Memory = "Memory", Network = "Network", Devices = "Mouse and headset";
        const double HzTolerance = 1.5;
        const string Dot = " \u00b7 ";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // All rows that exist on this PC, in the person's order, hidden ones included.
        public static List<Row> All(Snapshot snap, NetReading net, IList<DeviceReading> devices, Settings s)
        {
            var p = s.Current;
            var rows = new List<Row>();
            foreach (var d in snap.Displays.OrderByDescending(d => d.Primary).ThenByDescending(d => d.Active)) rows.Add(Display(d, p, WrongPort(d, s)));
            if (snap.DisplaysOk)
                foreach (var k in s.Displays.Where(k => snap.Displays.All(d => d.Key != k.Key)))
                    rows.Add(Display(new DisplayReading { Key = k.Key, Name = k.Name, Connector = k.Connector }, p));
            foreach (var c in snap.Chips.OrderByDescending(c => c.IsGpu)) rows.Add(Chip(c, p));
            foreach (var f in snap.Fans) rows.Add(Fan(f, snap, p));
            if (snap.Fans.Count == 0 && p.ShowFans) rows.Add(NoFans(snap.Sensors));
            if (snap.Ram != null) rows.Add(Ram(snap.Ram, p));
            if (net != null) rows.Add(Net(net, p));
            foreach (var d in devices.OrderByDescending(d => d.Kind == "mouse"))
                rows.Add(Device(d, p));

            foreach (var r in rows)
            {
                r.DefaultName = r.Name;
                string custom;
                if (p.Names.TryGetValue(r.Key, out custom) && !string.IsNullOrWhiteSpace(custom)) { r.Name = custom; r.Short = custom; }
                if (r.Short == null) r.Short = ShortName(r.Name);
                if (r.CompactValue == null) r.CompactValue = r.Value;
            }
            return Sort(rows, p.Order);
        }

        public static List<Row> Visible(List<Row> all, Profile p) { return all.Where(p.IsShown).ToList(); }

        // Rows the person has placed keep their place; a new row joins the end of its own group.
        public static List<Row> Sort(List<Row> rows, List<string> order)
        {
            if (order.Count == 0) return rows;
            var result = rows.Where(r => order.Contains(r.Key)).OrderBy(r => order.IndexOf(r.Key)).ToList();
            foreach (var r in rows.Where(r => !order.Contains(r.Key)))
            {
                int last = result.FindLastIndex(x => x.Group == r.Group);
                if (last >= 0) result.Insert(last + 1, r); else result.Add(r);
            }
            return result;
        }

        // Moves a row one place among the visible rows. Hidden rows keep their relative place.
        public static void Move(List<Row> all, Profile p, string key, int step)
        {
            var visible = Visible(all, p).Select(r => r.Key).ToList();
            int i = visible.IndexOf(key), j = i + step;
            if (i < 0 || j < 0 || j >= visible.Count) return;
            string other = visible[j];
            var keys = all.Select(r => r.Key).ToList();
            keys.Remove(key);
            keys.Insert(keys.IndexOf(other) + (step > 0 ? 1 : 0), key);
            // Keep places of rows that aren't here right now (an unplugged mouse, say).
            foreach (var k in p.Order.Where(k => !keys.Contains(k))) keys.Add(k);
            p.Order = keys;
        }

        // ---------------------------------------------------------------- displays

        public static double TargetHz(DisplayReading d, MonitorPref m)
        {
            return m != null && m.TargetHz > 0 ? m.TargetHz : (d.MaxHz > 0 ? d.MaxHz : d.Hz);
        }

        public static bool NeedsConfirm(DisplayReading d, Profile p)
        {
            MonitorPref m; p.Monitors.TryGetValue(d.Key, out m);
            return d.Active && TargetHz(d, m) > 0 && !p.MuteDisplays && (m == null || (!m.Confirmed && !m.InfoOnly));
        }

        public const string PortWarning = "Plugged into motherboard, NOT A GRAPHICS CARD";

        public static bool WrongPort(DisplayReading d, Settings s)
        {
            return d.Active && d.Motherboard == true && !s.Displays.Any(k => k.Key == d.Key && k.MotherboardOk);
        }

        static Row Display(DisplayReading d, Profile p, bool wrongPort)
        {
            var r = Display(d, p);
            if (!wrongPort) return r;
            r.Warning = PortWarning;
            if (r.Color != "red") r.Color = "yellow";
            // One question at a time: the expected settings can wait until the cable is sorted out.
            r.Pulse = false; r.Link = null;
            return r;
        }

        static Row Display(DisplayReading d, Profile p)
        {
            MonitorPref m;
            if (!p.Monitors.TryGetValue(d.Key, out m)) m = new MonitorPref();
            var r = new Row { Kind = RowKind.Display, Key = d.Key, Group = Displays, Name = d.Name };
            if (!d.Active)
            {
                r.Subtitle = "Display" + Dot + d.Connector; r.Value = "Off"; r.Detail = "switched off";
                return r;
            }
            r.Subtitle = (d.Primary ? "Main display" : "Display") + Dot + d.Width + "\u00d7" + d.Height + Dot + d.Connector;
            r.Value = Hz(d.Hz);
            double target = TargetHz(d, m);
            if (target <= 0) { r.Value = "N/A"; r.Detail = "refresh rate unknown"; return r; }
            if (m.InfoOnly) { r.Detail = "info only"; return r; }
            if (NeedsConfirm(d, p))
            {
                r.Color = "yellow"; r.Pulse = true;
                r.Detail = "expected " + Hz(target) + "?"; r.Link = "Confirm";
                return r;
            }
            var wrong = new List<string>();
            if (target > 0 && Math.Abs(d.Hz - target) > HzTolerance) wrong.Add("expected " + Hz(target));
            if (m.CheckRes && m.ResW > 0 && (d.Width != m.ResW || d.Height != m.ResH)) wrong.Add("expected " + m.ResW + "\u00d7" + m.ResH);
            if (m.CheckHdr && d.Hdr.HasValue && d.Hdr.Value != m.HdrOn) wrong.Add("HDR is " + OnOff(d.Hdr.Value));
            if (m.CheckGsync && d.Gsync.HasValue && d.Gsync.Value != m.GsyncOn) wrong.Add("G-Sync is " + OnOff(d.Gsync.Value));
            r.Color = wrong.Count == 0 ? "green" : "red";
            r.Detail = wrong.Count == 0 ? "as expected" : string.Join(Dot, wrong);
            return r;
        }

        static string OnOff(bool b) { return b ? "on" : "off"; }

        public static string Hz(double hz)
        {
            if (hz <= 0) return "? Hz";
            double whole = Math.Round(hz);
            return (Math.Abs(hz - whole) < 0.1 ? whole.ToString("0", Inv) : hz.ToString("0.00", Inv)) + " Hz";
        }

        // ---------------------------------------------------------------- graphics cards and processors

        // Yellow, orange, red. Red starts a few degrees under the chip's max.
        public static double[] AutoLimits(ChipReading c)
        {
            double red = c.Max - (c.IsGpu ? 6 : 7);
            return c.IsGpu ? new[] { red - 17, red - 7, red } : new[] { red - 12, red - 6, red };
        }

        public static double[] Limits(ChipReading c, Profile p)
        {
            double[] t;
            return p.TempLimits.TryGetValue(c.Key, out t) ? t : AutoLimits(c);
        }

        // The dot on the tray icon. "flashing": a chip is too hot, which wins over the rest. "yellow", a solid dot: something needs attention,
        // which is a display under its expected refresh rate or no internet. "green": no dot. Hidden rows don't count.
        public static string TrayColor(Snapshot snap, NetReading net, Profile p)
        {
            if (snap.Chips.Any(c => !p.Hidden.Contains(c.Key) && c.Temp >= Limits(c, p)[2])) return "flashing";
            foreach (var d in snap.Displays.Where(d => d.Active && !p.Hidden.Contains(d.Key)))
            {
                MonitorPref m; p.Monitors.TryGetValue(d.Key, out m);
                if ((m == null || !m.InfoOnly) && d.Hz > 0 && d.Hz < TargetHz(d, m) - HzTolerance) return "yellow";
            }
            if (net != null && net.Offline && !p.Hidden.Contains("net")) return "yellow";
            return "green";
        }

        // A monitor in the wrong port makes an otherwise quiet tray icon yellow until it is moved or confirmed.
        public static string TrayColor(Snapshot snap, NetReading net, Settings s)
        {
            string color = TrayColor(snap, net, s.Current);
            return color == "green" && snap.Displays.Any(d => WrongPort(d, s) && !s.Current.Hidden.Contains(d.Key)) ? "yellow" : color;
        }

        static Row Chip(ChipReading c, Profile p)
        {
            var r = new Row { Kind = RowKind.Chip, Key = c.Key, Group = Temps, Name = Regex.Replace(c.Name, @"\((R|TM)\)", "", RegexOptions.IgnoreCase), Subtitle = c.IsGpu ? "Graphics card" : "Processor" };
            if (c.Temp.HasValue)
            {
                var lim = Limits(c, p);
                double t = c.Temp.Value;
                r.Value = Temp(t, p);
                r.Color = t >= lim[2] ? "red" : t >= lim[1] ? "orange" : t >= lim[0] ? "yellow" : "green";
                r.Detail = r.Color == "red" ? "too hot" : r.Color == "orange" ? "hot" : r.Color == "yellow" ? "warm" : "normal";
            }
            else { r.Value = "N/A"; r.Detail = "no temperature"; }
            if (c.Load.HasValue)
            {
                string pct = Math.Round(c.Load.Value).ToString("0", Inv) + "%";
                r.Bar = Clamp(c.Load.Value);
                r.BarLabel = pct + " in use";
                r.CompactValue = r.Value + Dot + pct;
                if (!c.Temp.HasValue) { r.Value = pct; r.Detail = "in use"; r.CompactValue = pct; r.Bar = -1; r.BarLabel = null; r.Subtitle += Dot + "usage only"; }
            }
            return r;
        }

        // A resting fan is normal. It is only a problem when it was spinning, stopped, and its part is warm.
        static Row Fan(FanReading f, Snapshot snap, Profile p)
        {
            var r = new Row { Kind = RowKind.Fan, Key = f.Key, Group = Fans, Name = f.Name, Short = f.Name };
            var part = f.ChipKey != null ? snap.Chips.Where(c => c.Key == f.ChipKey) : snap.Chips.Where(c => !c.IsGpu);
            bool warm = part.Any(c => c.Temp.HasValue && c.Temp.Value >= Limits(c, p)[0]);
            if (f.Rpm > 0) { r.Color = "green"; r.Value = Math.Round(f.Rpm).ToString("0", Inv) + " RPM"; }
            else if (f.Stopped && warm) { r.Color = "red"; r.Value = "Stopped"; r.Detail = "while warm"; }
            else { r.Value = "Resting"; }
            return r;
        }

        // Stands in for the fans when there are none to list. Case fans are only unsupported once they have been looked for.
        static Row NoFans(SensorState sensors)
        {
            var r = new Row { Kind = RowKind.Fan, Key = "fans", Group = Fans, Name = "Fans", Detail = "fan speed" };
            if (sensors == SensorState.On) { r.Value = "Unsupported"; r.Tip = "No fan speeds were found on this computer."; }
            else if (sensors == SensorState.Starting) r.Value = "Checking";
            else if (sensors == SensorState.Off) { r.Value = "Needs permission"; r.Tip = "Case fans can only be read with admin rights. Click to turn them on."; }
            else { r.Value = "Needs driver"; r.Tip = "To read case fans, run the installer again and tick the PawnIO driver."; }
            return r;
        }

        public static string Temp(double c, Profile p)
        {
            return p.Fahrenheit ? Math.Round(c * 9 / 5 + 32).ToString("0", Inv) + "\u00b0F" : Math.Round(c).ToString("0", Inv) + "\u00b0C";
        }

        static double Clamp(double v) { return Math.Max(0, Math.Min(100, v)); }

        // ---------------------------------------------------------------- memory

        public static bool RamNeedsConfirm(RamReading m, Profile p) { return m.Speed > 0 && !p.RamConfirmed && !p.MuteRam; }

        static Row Ram(RamReading m, Profile p)
        {
            int pct = m.TotalGb > 0 ? (int)Math.Round(m.UsedGb / m.TotalGb * 100) : 0;
            var r = new Row { Kind = RowKind.Ram, Key = "ram", Group = Memory, Name = "Memory", Short = "RAM" };
            r.Subtitle = string.Join(Dot, new[] { m.Kind, m.Layout }.Where(x => !string.IsNullOrEmpty(x)));
            if (r.Subtitle.Length == 0) r.Subtitle = "System memory";
            if (m.TempOn) r.Subtitle += Dot + (m.Temp.HasValue ? Temp(m.Temp.Value, p) : "temperature N/A");
            r.Value = m.UsedGb.ToString("0.0", Inv) + " / " + m.TotalGb.ToString("0.0", Inv) + " GB";
            string sp = m.Speed > 0 ? m.Speed + " MT/s" : "speed unknown";
            r.Detail = sp;
            r.Bar = Clamp(pct);
            r.BarLabel = pct + "% in use";
            r.CompactValue = pct + "%" + (m.Speed > 0 ? Dot + sp : "") + (m.TempOn ? Dot + (m.Temp.HasValue ? Temp(m.Temp.Value, p) : "N/A") : "");
            r.Color = pct >= p.RamRed ? "red" : pct >= p.RamYellow ? "yellow" : "green";
            if (RamNeedsConfirm(m, p))
            {
                r.Detail = sp + "?"; r.Link = "Confirm";
                if (r.Color != "red") { r.Color = "yellow"; r.Pulse = true; }
            }
            else if (p.RamConfirmed && !p.MuteRam && p.RamExpected > 0 && m.Speed > 0 && m.Speed < p.RamExpected - 50)
            {
                r.Color = "red"; r.Detail = sp + Dot + "expected " + p.RamExpected;
            }
            return r;
        }

        // ---------------------------------------------------------------- network

        public static Row Net(NetReading n, Profile p)
        {
            string name = p.HideNetName || string.IsNullOrEmpty(n.Name) ? "Network" : n.Name;
            var r = new Row { Kind = RowKind.Net, Key = "net", Group = Network, Name = name, Short = name };
            if (!p.HideGraph && n.Down.Length > 1) { r.Down = n.Down; r.Up = n.Up; }
            if (n.Offline)
            {
                r.Color = "red"; r.Value = "Offline"; r.Detail = "since " + Clock(n.OfflineSince); r.Subtitle = n.Verdict;
                return r;
            }
            r.Color = "green";
            r.Subtitle = p.HideNetName ? "Connected" : string.Join(Dot, new[] { n.Adapter, n.Link }.Where(x => !string.IsNullOrEmpty(x)));
            r.Value = "\u2193 " + Mbps(n.DownMbps) + "  \u2191 " + Mbps(n.UpMbps);
            r.CompactValue = "\u2193 " + Mbps(n.DownMbps) + " \u2191 " + Mbps(n.UpMbps) + " Mbps";
            r.Detail = "Mbps";
            r.Link = "every " + p.NetSeconds.ToString(Inv) + " s \u25be";
            if (n.LastDrop.HasValue) r.Subtitle = "dropped " + Clock(n.LastDrop.Value) + " for " + n.LastDropMinutes + " min";
            else if (n.Checking) r.Subtitle = "checking the connection";
            return r;
        }

        static string Clock(DateTime t) { return t.ToString("t", CultureInfo.CurrentCulture); }

        static string Mbps(double v) { v = Math.Max(0, v); return v.ToString(v >= 100 ? "0" : "0.0", Inv); }

        // ---------------------------------------------------------------- mouse and headset

        static Row Device(DeviceReading d, Profile p)
        {
            var r = new Row { Kind = RowKind.Device, Key = d.Key, Group = Devices, Name = d.Name };
            string what = d.Kind == "headset" ? "Headset" : "Mouse";
            r.Subtitle = what + (d.Connection == "wireless" ? Dot + "wireless" : d.Connection == "bluetooth" ? Dot + "Bluetooth" : "");
            if (d.Connection == "wired") { r.Wired = true; r.Value = "Wired"; r.Detail = "no battery"; return r; }
            if (d.Status == "ok" && !d.Percent.HasValue)
            {
                // Some headsets give no level while they charge.
                r.Value = d.Charging ? "Charging" : "N/A"; r.Detail = "battery"; if (d.Charging) r.Color = "green";
                return r;
            }
            if (d.Status == "unsupported" || !d.Percent.HasValue)
            {
                r.Value = d.Status == "asleep" ? "Asleep" : "Unsupported"; r.Detail = d.Status == "asleep" ? "no reading yet" : "battery";
                return r;
            }
            if (d.Pods) return Pods(r, d, p);
            int pct = d.Percent.Value;
            r.Value = pct + "%";
            r.Color = d.Charging ? "green" : BatteryColor(pct, p);
            r.Detail = d.Status == "asleep" ? "asleep" : d.Charging ? "charging" : "battery";
            if (d.Status == "asleep" && d.ReadAt.HasValue) r.Tip = "Last read " + Clock(d.ReadAt.Value.ToLocalTime());
            return r;
        }

        static string BatteryColor(int pct, Profile p) { return pct <= p.BatteryRed ? "red" : pct <= p.BatteryYellow ? "yellow" : "green"; }

        // Both AirPods in one row. The color is for the lowest one that isn't charging.
        static Row Pods(Row r, DeviceReading d, Profile p)
        {
            string left = "L " + (d.Left.HasValue ? d.Left + "%" : "N/A"), right = "R " + (d.Right.HasValue ? d.Right + "%" : "N/A");
            r.Value = left + Dot + right;
            r.CompactValue = left + "  " + right;   // the compact row greys out what follows a dot
            var draining = new[] { d.LeftCharging ? null : d.Left, d.RightCharging ? null : d.Right }.Where(x => x.HasValue).ToList();
            r.Color = draining.Count == 0 ? "green" : BatteryColor(draining.Min().Value, p);
            bool l = d.Left.HasValue && d.LeftCharging, rt = d.Right.HasValue && d.RightCharging;
            r.Detail = d.Charging ? "charging" : l ? "left charging" : rt ? "right charging" : "battery";
            return r;
        }

        public static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string s = Regex.Replace(name, @"\((R|TM)\)", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^(NVIDIA|AMD|Intel|Logitech G|Logitech)\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^(GeForce|Core)\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+(\d+-Core\s+)?Processor$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s{2,}", " ").Trim();
            return s.Length == 0 ? name : s;
        }
    }
}
