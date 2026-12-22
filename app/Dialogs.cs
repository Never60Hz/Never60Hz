// The small windows for expected settings, limits and names.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PCMonitor
{
    public class DisplayDialog : DarkWindow
    {
        public DisplayDialog(MainWindow main, DisplayReading d, string name) : base(main, name, 390)
        {
            var p = main.Settings.Current;
            MonitorPref old; if (!p.Monitors.TryGetValue(d.Key, out old)) old = new MonitorPref();
            double hz = RowBuilder.TargetHz(d, old);
            int resW = old.CheckRes ? old.ResW : d.Width, resH = old.CheckRes ? old.ResH : d.Height;
            bool info = old.InfoOnly, res = old.CheckRes, hdr = old.CheckHdr, hdrOn = old.CheckHdr ? old.HdrOn : d.Hdr == true, gs = old.CheckGsync, gsOn = old.CheckGsync ? old.GsyncOn : d.Gsync == true;

            var checks = new StackPanel();
            checks.Children.Add(Ui.Heading("Expected refresh rate"));
            var choices = d.Choices.Select(x => (double)x).ToList();
            foreach (var extra in new[] { hz, Math.Round(d.Hz) }) if (extra > 0 && choices.All(c => Math.Abs(c - extra) > 1)) choices.Add(extra);
            choices = choices.OrderByDescending(x => x).ToList();
            double picked = choices.OrderBy(c => Math.Abs(c - hz)).FirstOrDefault();
            checks.Children.Add(Ui.Chips(choices, RowBuilder.Hz, picked, v => hz = v));
            checks.Children.Add(Ui.Hint("Running at " + RowBuilder.Hz(d.Hz) + " now. The highest at this resolution is " + RowBuilder.Hz(d.MaxHz) + "."));

            checks.Children.Add(Ui.Heading("Also check"));
            var resNote = "Expect " + resW + "\u00d7" + resH;
            checks.Children.Add(Ui.Toggle("Resolution", resNote, res, on => res = on));
            if (old.CheckRes && (resW != d.Width || resH != d.Height))
                checks.Children.Add(Indent(Ui.Link("Use the current " + d.Width + "\u00d7" + d.Height + " instead", "#AEB5C4", () => { old.ResW = d.Width; old.ResH = d.Height; Close(); main.Apply(); })));
            AddOnOff(checks, "HDR", d.Hdr, hdr, hdrOn, v => hdr = v, v => hdrOn = v, "This display has no HDR that Windows can report");
            AddOnOff(checks, "G-Sync", d.Gsync, gs, gsOn, v => gs = v, v => gsOn = v, "Not available on this display");
            checks.IsEnabled = !info; checks.Opacity = info ? 0.4 : 1;

            Body.Children.Add(checks);
            var only = Ui.Toggle("Info only", "Show the refresh rate without checking it", info, on => { info = on; checks.IsEnabled = !on; checks.Opacity = on ? 0.4 : 1; });
            only.Margin = new Thickness(0, 8, 0, 0); Body.Children.Add(only);

            Buttons("Confirm", () =>
            {
                p.Monitors[d.Key] = new MonitorPref
                {
                    Confirmed = true, InfoOnly = info, TargetHz = Math.Abs(hz - d.MaxHz) < 1 ? 0 : hz,
                    CheckRes = res, ResW = resW, ResH = resH, CheckHdr = hdr, HdrOn = hdrOn, CheckGsync = gs, GsyncOn = gsOn
                };
                Close(); main.Apply();
            });
        }

        static FrameworkElement Indent(FrameworkElement e) { e.Margin = new Thickness(8, 2, 0, 4); e.HorizontalAlignment = HorizontalAlignment.Left; return e; }

        static void AddOnOff(StackPanel to, string what, bool? now, bool check, bool expected, Action<bool> setCheck, Action<bool> setExpected, string missing)
        {
            if (!now.HasValue && !check) { var off = Ui.Toggle(what, missing, false, on => { }); off.IsEnabled = false; to.Children.Add(off); return; }
            var chips = Ui.Chips(new[] { true, false }, v => v ? "Should be on" : "Should be off", expected, setExpected);
            chips.Margin = new Thickness(8, 2, 0, 0); chips.Visibility = check ? Visibility.Visible : Visibility.Collapsed;
            to.Children.Add(Ui.Toggle(what, now.HasValue ? (now.Value ? "On now" : "Off now") : "Can't be read right now", check, on => { setCheck(on); chips.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }));
            to.Children.Add(chips);
        }
    }

    // Shared by the dialogs that take numbers.
    static class Numbers
    {
        public static bool Read(TextBox f, double min, double max, out double v)
        {
            string s = f.Text.Trim().Replace(',', '.');
            return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && v >= min && v <= max;
        }

        public static FrameworkElement Line(string color, string text, TextBox field, string unit)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Ui.Status(color), Margin = new Thickness(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center });
            left.Children.Add(Ui.Label(text));
            var u = Ui.Label(unit, 12, "#7D8699"); u.VerticalAlignment = VerticalAlignment.Center; u.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(field, 1); Grid.SetColumn(u, 2);
            g.Children.Add(left); g.Children.Add(field); g.Children.Add(u);
            return g;
        }

        public static TextBlock Error() { var t = Ui.Label("", 11.5, "#F87171"); t.Margin = new Thickness(0, 4, 0, 0); t.Visibility = Visibility.Collapsed; return t; }
        public static void Say(TextBlock t, string text) { t.Text = text; t.Visibility = Visibility.Visible; }
    }

    public class RamDialog : DarkWindow
    {
        public RamDialog(MainWindow main) : base(main, "RAM speed", 360)
        {
            var p = main.Settings.Current; var ram = main.Snap.Ram;
            var ask = Ui.Label(ram.Speed > 0 ? "Your RAM is running at " + ram.Speed + " MT/s. Is that the speed it should run at?" : "Windows doesn't report the speed of this RAM."); ask.Margin = new Thickness(0, 12, 0, 0);
            Body.Children.Add(ask);
            Body.Children.Add(Ui.Hint("The right speed is printed on the RAM's box, for example DDR5-5600. A lower number here often means XMP or EXPO is off."));
            Body.Children.Add(Ui.Heading("Expected speed (MT/s)"));
            var field = Ui.Field((p.RamExpected > 0 ? p.RamExpected : ram.Speed).ToString(), 110); Body.Children.Add(field);
            var error = Numbers.Error(); Body.Children.Add(error);
            Buttons("Confirm", () =>
            {
                double v;
                if (!Numbers.Read(field, 200, 20000, out v)) { Numbers.Say(error, "Type a speed such as 5600."); return; }
                p.RamExpected = (int)v; p.RamConfirmed = true; p.MuteRam = false;
                Close(); main.Apply();
            });
        }
    }

    public class LimitsDialog : DarkWindow
    {
        public LimitsDialog(MainWindow main, ChipReading c, string name) : base(main, name, 360)
        {
            var p = main.Settings.Current;
            string unit = p.Fahrenheit ? "\u00b0F" : "\u00b0C";
            Func<double, double> show = v => Math.Round(p.Fahrenheit ? v * 9 / 5 + 32 : v), store = v => p.Fahrenheit ? (v - 32) * 5 / 9 : v;
            var auto = RowBuilder.AutoLimits(c); var now = RowBuilder.Limits(c, p);
            Body.Children.Add(Ui.Heading("Change color from"));
            var fields = new List<TextBox>();
            string[] colors = { "yellow", "orange", "red" }, words = { "Warm", "Hot", "Too hot" };
            for (int i = 0; i < 3; i++) { var f = Ui.Field(show(now[i]).ToString("0"), 64); fields.Add(f); Body.Children.Add(Numbers.Line(colors[i], words[i], f, unit)); }
            Body.Children.Add(Ui.Hint("Automatic for this chip: " + string.Join(", ", auto.Select(v => show(v).ToString("0"))) + " " + unit + ". Red starts a few degrees under its highest safe temperature of " + show(c.Max).ToString("0") + " " + unit + "."));
            var reset = Ui.Link("Use automatic", "#34D399", () => { p.TempLimits.Remove(c.Key); Close(); main.Apply(); }); reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 8, 0, 0);
            Body.Children.Add(reset);
            var error = Numbers.Error(); Body.Children.Add(error);
            Buttons("Save", () =>
            {
                var v = new double[3];
                for (int i = 0; i < 3; i++) if (!Numbers.Read(fields[i], show(20), show(120), out v[i])) { Numbers.Say(error, "Use temperatures from " + show(20) + " to " + show(120) + " " + unit + "."); return; }
                if (v[0] >= v[1] || v[1] >= v[2]) { Numbers.Say(error, "Each limit has to be higher than the one above it."); return; }
                if (!v.SequenceEqual(now.Select(show))) p.TempLimits[c.Key] = v.Select(store).ToArray();
                Close(); main.Apply();
            });
        }
    }

    // Yellow and red limits in percent, for batteries or for RAM use.
    public class PairDialog : DarkWindow
    {
        public PairDialog(MainWindow main, bool battery) : base(main, battery ? "Battery limits" : "RAM usage limits", 330)
        {
            var p = main.Settings.Current;
            Body.Children.Add(Ui.Heading(battery ? "Change color at or below" : "Change color from"));
            var yellow = Ui.Field((battery ? p.BatteryYellow : p.RamYellow).ToString(), 64); var red = Ui.Field((battery ? p.BatteryRed : p.RamRed).ToString(), 64);
            Body.Children.Add(Numbers.Line("yellow", battery ? "Getting low" : "Getting full", yellow, "%"));
            Body.Children.Add(Numbers.Line("red", battery ? "Charge now" : "Nearly full", red, "%"));
            if (battery) Body.Children.Add(Ui.Hint("Used for every mouse and headset."));
            var error = Numbers.Error(); Body.Children.Add(error);
            Buttons("Save", () =>
            {
                double y, r;
                if (!Numbers.Read(yellow, 1, 99, out y) || !Numbers.Read(red, 1, 99, out r)) { Numbers.Say(error, "Use whole numbers from 1 to 99."); return; }
                y = Math.Round(y); r = Math.Round(r);
                if (battery ? r >= y : y >= r) { Numbers.Say(error, battery ? "Red has to be lower than yellow." : "Red has to be higher than yellow."); return; }
                if (battery) { p.BatteryYellow = (int)y; p.BatteryRed = (int)r; } else { p.RamYellow = (int)y; p.RamRed = (int)r; }
                Close(); main.Apply();
            });
        }
    }

    public class TextDialog : DarkWindow
    {
        // The check returns a message when the text can't be used, or null when it is fine.
        public TextDialog(Window owner, string title, string label, string text, string hint, string ok, Func<string, string> check, Action<string> save) : base(owner, title, 340)
        {
            Body.Children.Add(Ui.Heading(label));
            var field = Ui.Field(text, double.NaN); field.HorizontalAlignment = HorizontalAlignment.Stretch; field.MaxLength = 40; Body.Children.Add(field);
            if (hint != null) Body.Children.Add(Ui.Hint(hint));
            var error = Numbers.Error(); Body.Children.Add(error);
            Loaded += (s, e) => field.Focus();
            Buttons(ok, () =>
            {
                string v = field.Text.Trim(), bad = check(v);
                if (bad != null) { Numbers.Say(error, bad); return; }
                Close(); save(v);
            });
        }
    }

    public class RenameDialog : TextDialog
    {
        public RenameDialog(MainWindow main, Row r)
            : base(main, "Rename", "Name", r.Name, "Leave it empty to use \u201c" + (r.DefaultName ?? r.Name) + "\u201d.", "Save", v => null, v =>
            {
                var names = main.Settings.Current.Names;
                if (v.Length == 0 || v == r.DefaultName) names.Remove(r.Key); else names[r.Key] = v;
                main.Apply();
            }) { }
    }
}
