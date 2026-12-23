// The settings window: general, limits, profiles and about.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCMonitor
{
    public class SettingsWindow : DarkWindow
    {
        readonly MainWindow main;
        readonly StackPanel page = new StackPanel { MinHeight = 330, Margin = new Thickness(0, 2, 12, 0) };
        readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -12, 0) };
        StackPanel box;      // the section that Row adds to
        Profile P { get { return main.Settings.Current; } }

        public SettingsWindow(MainWindow main, string first = "General") : base(main, "Settings", 440)
        {
            this.main = main;
            var tabs = Ui.Chips(new[] { "General", "Limits", "Profiles", "About" }, t => t, first, Open);
            tabs.Margin = new Thickness(0, 10, 0, 0);
            Body.Children.Add(tabs); Body.Children.Add(view);
            view.MaxHeight = Math.Max(150, Math.Floor(Screens.WorkArea(main).Height - 150));      // the title bar, the tabs and the edges take a little under 150
            view.Content = page;
            Open(first);
        }

        void Open(string tab)
        {
            page.Children.Clear(); view.ScrollToTop();
            if (tab == "General") General(); else if (tab == "Limits") Limits(); else if (tab == "Profiles") Profiles(); else About();
        }

        // Every section is a box with its title on top and a thin line above each row.
        void Box(string title)
        {
            var t = Ui.Label(title, 15, "#F2F4F8"); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(14, 9, 14, 10);
            Box(t);
        }

        void Box(UIElement title)
        {
            box = new StackPanel { Children = { title } };
            var edge = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 12, 0, 0), Child = box };
            Ui.Paint(edge, Border.BackgroundProperty, "#181B22"); Ui.Paint(edge, Border.BorderBrushProperty, "#2C313D");
            page.Children.Add(edge);
        }

        void Row(params UIElement[] parts)
        {
            var row = new StackPanel { Margin = new Thickness(14, 10, 14, 11) };
            foreach (var p in parts) row.Children.Add(p);
            Line(); box.Children.Add(row);
        }

        void Line()
        {
            var line = new Border { Height = 1 };
            Ui.Paint(line, Border.BackgroundProperty, "#2C313D"); box.Children.Add(line);
        }

        // The switch has its own space around it, which lights up when pointed at.
        void Toggle(string text, string note, bool on, Action<bool> set)
        {
            var t = Ui.Toggle(text, note, on, set); t.Margin = new Thickness(6, 4, 6, 4);
            Line(); box.Children.Add(t);
        }

        void Switch(string text, string note, bool on, Action<bool> set) { Toggle(text, note, on, v => { set(v); main.Apply(); }); }

        void General()
        {
            Box("Windows");
            bool with = false; try { with = Startup.WithWindows; } catch { }
            Toggle("Start with Windows", "Opens in the compact view", with, v => { try { Startup.WithWindows = v; } catch (Exception ex) { SettingsStore.Log("Start with Windows could not be changed: " + ex.Message); } });
            var tray = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Text = "To keep the tray icon next to the clock, turn on " + AppInfo.Name + " under \u201cOther system tray icons\u201d." };
            Ui.Paint(tray, TextBlock.ForegroundProperty, "#7D8699");
            var open = Ui.Link("Open taskbar settings", "#34D399", () => Explorer("ms-settings:taskbar")); open.Margin = new Thickness(0, 3, 0, 0); open.HorizontalAlignment = HorizontalAlignment.Left; open.FontSize = 11.5;
            Row(tray, open);
            Box("Hotkey");
            HotkeyRow();
            Box("Look");
            ThemeRow();
            Switch("Fahrenheit", "Show temperatures in \u00b0F", P.Fahrenheit, v => P.Fahrenheit = v);
            Switch("Network graph", "Download and upload over the last 30 seconds", !P.HideGraph, v => P.HideGraph = !v);
            Switch("Hide the PC name", null, P.HidePcName, v => P.HidePcName = v);
            Switch("Hide the connection name", "Shows \u201cNetwork\u201d instead", P.HideNetName, v => P.HideNetName = v);
            Box("Checks");
            Switch("Ask me to confirm new displays", "When off, each display's highest refresh rate is expected", !P.MuteDisplays, v => P.MuteDisplays = !v);
            Switch("Check my RAM speed", "When off, the speed is only shown", !P.MuteRam, v => P.MuteRam = !v);
            Switch("Notice when the internet drops", "Sends a tiny ping every 5 seconds", P.PingCheck, v => P.PingCheck = v);
        }

        void ThemeRow()
        {
            var name = Ui.Label("Theme"); name.VerticalAlignment = VerticalAlignment.Center;
            var chips = Ui.Chips(new[] { Palette.Dark, Palette.Light, Palette.Windows }, t => t == Palette.Windows ? "Match Windows" : t, main.Settings.Theme, t => { main.Settings.Theme = t; main.Apply(); });
            chips.HorizontalAlignment = HorizontalAlignment.Right; chips.Margin = new Thickness(0, 0, -6, -6);      // the last one has a gap after it
            Row(new Grid { Children = { name, chips } });
        }

        // Click the box, then press the new combination.
        void HotkeyRow()
        {
            var hint = Ui.Hint(""); hint.Margin = new Thickness(0, 6, 0, 0);
            Button box = null, none = null;
            bool listening = false;
            Action<string> show = problem =>
            {
                string now = main.Settings.Hotkey;
                box.Content = listening ? "Press the keys\u2026" : now.Length > 0 ? now : "None";
                none.Visibility = now.Length > 0 && !listening ? Visibility.Visible : Visibility.Collapsed;
                bool bad = problem != null || !listening && !main.HotkeyWorks;
                hint.Text = problem ?? (listening ? "Hold two of Ctrl, Alt and Shift and press another key. Esc cancels."
                          : !main.HotkeyWorks ? "Another program already uses " + now + ". Click it to choose a different one."
                          : now.Length > 0 ? "Works everywhere, also during a game. Click it to change it." : "Click the box to choose one.");
                Ui.Paint(hint, TextBlock.ForegroundProperty, bad ? "#FACC15" : "#7D8699");
            };
            Action stop = () => { if (!listening) return; listening = false; main.HotkeyWorks = main.Hotkey.Use(main.Settings.Hotkey); show(null); };
            box = Ui.Button("", "Secondary", () => { listening = true; main.Hotkey.Release(); box.Focus(); show(null); });
            box.MinWidth = 130; box.ToolTip = "Change the hotkey";
            none = Ui.Button("Remove", "Secondary", () => { main.SetHotkey(""); show(null); }); none.Margin = new Thickness(0, 0, 8, 0);
            box.PreviewKeyDown += (s, e) =>
            {
                if (!listening) return;
                e.Handled = true;
                var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
                if (key == Key.Escape) { stop(); return; }
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return;
                if (!Hotkey.Allowed(Keyboard.Modifiers, key)) { show("That one can't be used. Hold two of Ctrl, Alt and Shift and press another key."); return; }
                listening = false; main.SetHotkey(Hotkey.Text(Keyboard.Modifiers, key)); show(null);
            };
            box.PreviewKeyUp += (s, e) => { if (listening) e.Handled = true; };      // so Space or Enter doesn't press the button again
            box.LostKeyboardFocus += (s, e) => stop();
            Closed += (s, e) => stop();
            var name = Ui.Label("Show or hide the window"); name.VerticalAlignment = VerticalAlignment.Center;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { none, box } };
            Row(new Grid { Children = { name, buttons } }, hint);
            show(null);
        }

        void Limits()
        {
            Box("Temperature");
            var snap = main.Snap;
            if (snap == null || snap.Chips.Count == 0) Row(Ui.Label("No temperatures yet.", 11.5, "#7D8699"));
            else
                foreach (var chip in snap.Chips)
                {
                    var c = chip;
                    var row = main.AllRows.FirstOrDefault(r => r.Key == c.Key);
                    string name = row == null ? c.Name : row.Name;
                    var now = RowBuilder.Limits(c, P);
                    Limit(name, string.Join(", ", now.Select(v => RowBuilder.Temp(v, P))) + (P.TempLimits.ContainsKey(c.Key) ? "" : " \u00b7 automatic"), () => new LimitsDialog(main, c, name).ShowDialog());
                }
            Box("Percent");
            Limit("RAM usage", "Yellow from " + P.RamYellow + "%, red from " + P.RamRed + "%", () => new PairDialog(main, false).ShowDialog());
            Limit("Mouse and headset battery", "Yellow at " + P.BatteryYellow + "%, red at " + P.BatteryRed + "%", () => new PairDialog(main, true).ShowDialog());
        }

        void Limit(string name, string note, Action change)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel(); t.Children.Add(Ui.Label(name)); t.Children.Add(Ui.Label(note, 11, "#7D8699"));
            var link = Ui.Link("Change", "#34D399", () => { change(); Open("Limits"); }); link.VerticalAlignment = VerticalAlignment.Center; link.FontSize = 12;
            Grid.SetColumn(link, 1); g.Children.Add(t); g.Children.Add(link); Row(g);
        }

        void Profiles()
        {
            var s = main.Settings;
            Box("Saved settings");
            var hint = Ui.Hint("A profile remembers the view, the rows, the names and every limit. Changes save to the one in use."); hint.Margin = new Thickness(0);
            var chips = Ui.Chips(s.Profiles.Select(p => p.Name), n => n, s.Active, n => { main.UseProfile(n); Topmost = main.Topmost; Activate(); });
            chips.Margin = new Thickness(0, 0, -6, -6);
            Row(hint); Row(chips);
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            Func<string, Profile, string> check = (v, self) => v.Length == 0 ? "Type a name first." : s.NameTaken(v, self) ? "That name is already used." : null;
            bar.Children.Add(Ui.Button("Save as new\u2026", "Secondary", () =>
                new TextDialog(main, "New profile", "Name", "", "Starts as a copy of \u201c" + s.Active + "\u201d.", "Save", v => check(v, null), v => { s.Profiles.Add(P.Copy(v)); main.UseProfile(v); }).ShowDialog()));
            bar.Children.Add(Ui.Button("Rename\u2026", "Secondary", () =>
                new TextDialog(main, "Rename profile", "Name", s.Active, null, "Save", v => check(v, P), v => { var p = P; p.Name = v; s.Active = v; main.SaveSoon(); }).ShowDialog()));
            var del = Ui.Button("Delete", "Secondary", () => { });
            del.IsEnabled = s.Profiles.Count > 1;
            bool sure = false;
            del.Click += (a, b) =>
            {
                if (!sure) { sure = true; del.Content = "Really delete?"; del.Foreground = Ui.Status("red"); return; }
                s.Profiles.Remove(P); main.UseProfile(s.Profiles[0].Name); Open("Profiles");
            };
            bar.Children.Add(del);
            foreach (Button b in bar.Children) { b.Margin = new Thickness(0, 0, 8, 0); if (b != del) b.Click += (x, y) => Open("Profiles"); }
            Row(bar);
        }

        void About()
        {
            var logo = Ui.Load<StackPanel>("Logo.xaml"); Ui.SizeLogo(logo, 18, 1); logo.Margin = new Thickness(14, 10, 14, 11);
            var version = Ui.Label(Updates.Version, 12, "#7D8699"); version.FontWeight = FontWeights.Normal; version.VerticalAlignment = VerticalAlignment.Center; version.Margin = new Thickness(10, 3, 0, 0);
            logo.Children.Add(version); Box(logo);
            Row(Ui.Label("Free and open source, under the GNU GPL v3. It only reads your PC and never changes a setting."));
            var said = Ui.Hint(""); said.Visibility = Visibility.Collapsed;
            Updates.Result found = null;
            Button check = null, install = null;
            var open = Ui.Link("Open the download page", "#34D399", () => Updates.Open(found.Url)); open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(0, 6, 0, 0); open.Visibility = Visibility.Collapsed;
            Action<string> say = t => { said.Text = t; said.Visibility = Visibility.Visible; };
            check = Ui.Button("Check for updates", "Secondary", async () =>
            {
                check.IsEnabled = false; install.Visibility = open.Visibility = Visibility.Collapsed; say("Checking\u2026");
                found = await Updates.Check();
                say(found.Text); check.IsEnabled = true;
                if (found.CanInstall) install.Visibility = Visibility.Visible; else if (found.Url != null) open.Visibility = Visibility.Visible;
            });
            install = Ui.Button("Download and install", "Primary", async () =>
            {
                check.IsEnabled = install.IsEnabled = false; say("Downloading\u2026");
                string answer = await Updates.Install(found, percent => Dispatcher.BeginInvoke(new Action(() => { if (!install.IsEnabled) say("Downloading\u2026 " + percent + "%"); })));
                check.IsEnabled = install.IsEnabled = true; say(answer);
            });
            install.Visibility = Visibility.Collapsed;
            Row(AtLeft(check), said, open, AtLeft(install, 8));

            Box("Processor and RAM temperature, case fans");
            var state = Ui.Hint(main.Sensors == SensorState.On || main.Sensors == SensorState.Starting ? "On. A small separate program reads them with admin rights and closes with the app."
                      : main.Sensors == SensorState.Off ? "Off. Windows asks for permission, because reading them needs admin rights."
                      : "Not available. To add them, run the installer again and tick the PawnIO driver.");
            if (main.Sensors == SensorState.Off) Row(AtLeft(Ui.Button("Turn on", "Secondary", () => { main.TurnOnTemperatures(); Close(); })), state);
            else { state.Margin = new Thickness(0); Row(state); }
            Box("Trouble?");
            var note = Ui.Hint("Copies the readings and what was found, so you can paste them when asking for help. Look through them first, because they include the names and ids of your devices.");
            Button copy = null;
            copy = Ui.Button("Copy details", "Secondary", () => { try { Clipboard.SetDataObject(main.Diagnostics, true); copy.Content = "Copied"; } catch { copy.Content = "Try again"; } });
            Row(AtLeft(copy), note);
        }

        static Button AtLeft(Button b, double top = 0) { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, top, 0, 4); return b; }

        static void Explorer(string url)
        {
            try { Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + url + "\""); } catch { }
        }
    }
}
