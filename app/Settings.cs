// What people can change, and the profiles that hold it. No Windows or UI code here, so it can be tested anywhere.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PCMonitor
{
    public class MonitorPref
    {
        public bool Confirmed { get; set; }
        public double TargetHz { get; set; }      // 0 = use the monitor's max
        public bool InfoOnly { get; set; }
        public bool CheckRes { get; set; }
        public int ResW { get; set; }
        public int ResH { get; set; }
        public bool CheckHdr { get; set; }
        public bool HdrOn { get; set; }
        public bool CheckGsync { get; set; }
        public bool GsyncOn { get; set; }
    }

    // Everything one named profile remembers.
    public class Profile
    {
        public string Name { get; set; } = "Default";

        // view
        public bool Compact { get; set; }
        public int Opacity { get; set; } = 100;    // 100, 66 or 33
        public double Scale { get; set; } = 1.0;
        public bool OnTop { get; set; } = true;
        public double PollSeconds { get; set; } = 2.5;
        public double NetSeconds { get; set; } = 0.5;
        public bool Fahrenheit { get; set; }

        // hidden names
        public bool HidePcName { get; set; }
        public bool HideNetName { get; set; }
        public bool HideGraph { get; set; }

        // rows
        public List<string> Order { get; set; } = new List<string>();
        public List<string> Hidden { get; set; } = new List<string>();
        public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
        public List<string> ShownWired { get; set; } = new List<string>();   // wired mice and headsets are hidden unless listed here
        public bool ShowFans { get; set; }

        // targets and limits
        public Dictionary<string, MonitorPref> Monitors { get; set; } = new Dictionary<string, MonitorPref>();
        public bool MuteDisplays { get; set; }
        public bool RamConfirmed { get; set; }
        public int RamExpected { get; set; }
        public bool MuteRam { get; set; }
        public Dictionary<string, double[]> TempLimits { get; set; } = new Dictionary<string, double[]>();   // yellow, orange, red in C
        public int RamYellow { get; set; } = 80;
        public int RamRed { get; set; } = 90;
        public int BatteryYellow { get; set; } = 40;
        public int BatteryRed { get; set; } = 20;
        public bool PingCheck { get; set; } = true;

        public MonitorPref Monitor(string key)
        {
            MonitorPref m;
            if (!Monitors.TryGetValue(key, out m)) Monitors[key] = m = new MonitorPref();
            return m;
        }

        // Old or hand-edited files can hold anything, so bring every value back into range.
        public void Repair()
        {
            if (string.IsNullOrWhiteSpace(Name)) Name = "Default";
            if (Opacity != 66 && Opacity != 33) Opacity = 100;
            if (!(Scale >= 0.6 && Scale <= 1.8)) Scale = 1.0;
            if (!Rates.Poll.Contains(PollSeconds)) PollSeconds = 2.5;
            if (!Rates.Net.Contains(NetSeconds)) NetSeconds = 0.5;
            Order = Order ?? new List<string>();
            Hidden = Hidden ?? new List<string>();
            ShownWired = ShownWired ?? new List<string>();
            Names = Names ?? new Dictionary<string, string>();
            Monitors = Monitors ?? new Dictionary<string, MonitorPref>();
            foreach (var k in Monitors.Where(x => x.Value == null).Select(x => x.Key).ToList()) Monitors.Remove(k);
            TempLimits = TempLimits ?? new Dictionary<string, double[]>();
            foreach (var k in TempLimits.Where(x => x.Value == null || x.Value.Length != 3).Select(x => x.Key).ToList()) TempLimits.Remove(k);
            if (RamYellow < 1 || RamRed > 100 || RamYellow >= RamRed) { RamYellow = 80; RamRed = 90; }
            if (BatteryRed < 1 || BatteryYellow > 100 || BatteryRed >= BatteryYellow) { BatteryYellow = 40; BatteryRed = 20; }
        }

        public bool IsShown(Row r)
        {
            if (r.Kind == RowKind.Fan) return ShowFans;
            return r.Wired ? ShownWired.Contains(r.Key) : !Hidden.Contains(r.Key);
        }

        // Fans share one switch, so hiding any fan hides them all.
        public void Show(Row r, bool on)
        {
            if (r.Kind == RowKind.Fan) { ShowFans = on; return; }
            var list = r.Wired ? ShownWired : Hidden;
            list.Remove(r.Key);
            if (on == r.Wired) list.Add(r.Key);
        }

        public Profile Copy(string name)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            var p = js.Deserialize<Profile>(js.Serialize(this));
            p.Name = name; p.Repair();
            return p;
        }

        // A display that moved to another port gets a new id; carry its choices over.
        public void MoveKey(string from, string to)
        {
            MonitorPref m;
            if (Monitors.TryGetValue(from, out m)) { Monitors.Remove(from); Monitors[to] = m; }
            string n;
            if (Names.TryGetValue(from, out n)) { Names.Remove(from); Names[to] = n; }
            int i = Order.IndexOf(from); if (i >= 0) Order[i] = to;
            i = Hidden.IndexOf(from); if (i >= 0) Hidden[i] = to;
        }

        public void Forget(string key)
        {
            Monitors.Remove(key); Names.Remove(key); Order.Remove(key); Hidden.Remove(key);
        }
    }

    public static class Rates
    {
        public static readonly double[] Poll = { 1, 2.5, 5, 10 };
        public static readonly double[] Net = { 0.5, 1, 2, 5 };
    }

    public class KnownDisplay
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Connector { get; set; }
        public bool MotherboardOk { get; set; }   // the person confirmed they want it plugged into the motherboard
    }

    public class Settings
    {
        public int Version { get; set; } = 3;
        public string Active { get; set; } = "Default";
        public List<Profile> Profiles { get; set; } = new List<Profile>();
        public List<KnownDisplay> Displays { get; set; } = new List<KnownDisplay>();
        public double? Left { get; set; }
        public double? Top { get; set; }
        public string Hotkey { get; set; } = PCMonitor.Hotkey.Default;      // shows or hides the window, empty for none
        public string Theme { get; set; } = Palette.Dark;      // Dark, Light, or Windows to match the PC

        [System.Web.Script.Serialization.ScriptIgnore]
        public Profile Current { get { return Profiles.FirstOrDefault(p => p.Name == Active) ?? Profiles[0]; } }

        public void Repair()
        {
            Profiles = (Profiles ?? new List<Profile>()).Where(p => p != null).ToList();
            if (Profiles.Count == 0) Profiles.Add(new Profile());
            foreach (var p in Profiles) p.Repair();
            System.Windows.Input.ModifierKeys modifiers; System.Windows.Input.Key key;
            if (!PCMonitor.Hotkey.Parse(Hotkey, out modifiers, out key)) Hotkey = "";
            if (Theme != Palette.Light && Theme != Palette.Windows) Theme = Palette.Dark;
            Displays = (Displays ?? new List<KnownDisplay>()).Where(d => d != null && !string.IsNullOrEmpty(d.Key)).ToList();
            Active = Current.Name;
        }

        public bool NameTaken(string name, Profile except = null)
        {
            return Profiles.Any(p => p != except && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // Remember every display seen, so one that is switched off stays listed as Off.
        // Returns true when something changed and the file should be saved.
        public bool Remember(IList<DisplayReading> found)
        {
            bool changed = false;
            foreach (var d in found)
            {
                var k = Displays.FirstOrDefault(x => x.Key == d.Key);
                if (k == null)
                {
                    // Same model, new id, and the old id is gone: it was plugged into another port.
                    var moved = Displays.FirstOrDefault(x => Model(x.Key) == Model(d.Key) && x.Name == d.Name && found.All(f => f.Key != x.Key));
                    if (moved != null)
                    {
                        foreach (var p in Profiles) p.MoveKey(moved.Key, d.Key);
                        moved.Key = d.Key; moved.Connector = d.Connector;
                    }
                    else Displays.Add(new KnownDisplay { Key = d.Key, Name = d.Name, Connector = d.Connector });
                    changed = true;
                }
                else if (k.Name != d.Name || k.Connector != d.Connector) { k.Name = d.Name; k.Connector = d.Connector; changed = true; }
                // On the graphics card now, so ask again if it ever goes back.
                if (d.Motherboard == false)
                    foreach (var x in Displays.Where(x => x.Key == d.Key && x.MotherboardOk)) { x.MotherboardOk = false; changed = true; }
            }
            return changed;
        }

        // "\\?\DISPLAY#ABC1234#5&...#{guid}" -> "ABC1234"
        static string Model(string key)
        {
            var parts = (key ?? "").Split('#');
            return parts.Length > 1 ? parts[1] : key;
        }
    }
}
