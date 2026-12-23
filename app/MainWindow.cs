// The main window, in its full and compact forms.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PCMonitor
{
    public class MainWindow : Window
    {
        const double FullWidth = 440, CompactWidth = 300, SmallestStale = 12;
        static readonly int[] OpacitySteps = { 100, 66, 33 };

        public readonly Settings Settings;
        readonly ISource source;
        readonly DateTime started = DateTime.UtcNow;
        readonly Dictionary<string, RowView> views = new Dictionary<string, RowView>();
        readonly DispatcherTimer timer = new DispatcherTimer(), saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        List<Row> all = new List<Row>();
        Snapshot shown;
        string shape;                 // what the row list was last built for
        bool compact, stale;
        DateTime listClosedAt, menuClosedAt;
        string menuKey;               // the row whose menu was open last
        enum Ask { No, Question, Button }
        Ask ask;                      // about the temperatures that need permission

        readonly Border card, titleBar, pill, rowsCard;
        readonly ScaleTransform zoom;
        readonly StackPanel logo;
        readonly TextBlock machine, pillText, footer, rateLink;
        readonly Ellipse titleDot, pillDot, footerDot;
        readonly StackPanel buttons, body, rows;
        readonly ScrollViewer scroll;
        readonly Grid footerBar;
        readonly Button pin, fade, shrink, list;

        Profile P { get { return Settings.Current; } }
        public Snapshot Snap { get { return shown; } }
        public string Diagnostics { get { return source.Diagnostics; } }
        public List<Row> AllRows { get { return all; } }
        public string StatusColor = "grey";
        public event Action StatusChanged;

        // The rows to show on the tray card, read fresh.
        public List<Row> CurrentRows()
        {
            var snap = source.Latest;
            return snap == null ? new List<Row>() : RowBuilder.Visible(RowBuilder.All(snap, source.Net, source.Devices, Settings), P);
        }

        public MainWindow(Settings settings, ISource source, bool startCompact)
        {
            Settings = settings; this.source = source;
            compact = startCompact || P.Compact;
            ask = startCompact ? Ask.Button : Ask.Question;

            Title = AppInfo.Name; Icon = Ui.Icon; FontFamily = Ui.Font;
            SizeToContent = SizeToContent.WidthAndHeight; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize; UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            card = Ui.Load<Border>("Main.xaml"); Content = card;
            titleBar = Get<Border>("TitleBar"); pill = Get<Border>("Pill"); rowsCard = Get<Border>("RowsCard"); zoom = Get<ScaleTransform>("Zoom");
            logo = Ui.Load<StackPanel>("Logo.xaml"); Get<ContentControl>("Title").Content = logo; machine = Get<TextBlock>("Machine"); pillText = Get<TextBlock>("PillText"); footer = Get<TextBlock>("Footer"); rateLink = Get<TextBlock>("RateLink");
            titleDot = Get<Ellipse>("TitleDot"); pillDot = Get<Ellipse>("PillDot"); footerDot = Get<Ellipse>("FooterDot");
            buttons = Get<StackPanel>("Buttons"); body = Get<StackPanel>("Body"); rows = Get<StackPanel>("Rows"); scroll = Get<ScrollViewer>("Scroll"); footerBar = Get<Grid>("FooterBar");
            pin = Get<Button>("BtnPin"); fade = Get<Button>("BtnFade"); shrink = Get<Button>("BtnCompact"); list = Get<Button>("BtnList");
            pin.Content = Ui.Res("IconPin"); fade.Content = Ui.Res("IconFade"); list.Content = Ui.Res("IconList");
            var gear = Get<Button>("BtnGear"); gear.Content = Ui.Res("IconGear");
            var min = Get<Button>("BtnMin"); min.Content = Ui.Res("IconMin");
            var close = Get<Button>("BtnClose"); close.Content = Ui.Res("IconClose");

            titleBar.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } SavePlace(); };
            titleBar.MouseRightButtonUp += (s, e) => { e.Handled = true; ShowTitleMenu(); };
            pin.Click += (s, e) => { P.OnTop = !P.OnTop; Apply(); };
            fade.Click += (s, e) => { P.Opacity = OpacitySteps[(Array.IndexOf(OpacitySteps, P.Opacity) + 1) % OpacitySteps.Length]; Apply(); };
            shrink.Click += (s, e) => { compact = !compact; P.Compact = compact; Apply(); };
            list.Click += (s, e) => ShowList();
            gear.Click += (s, e) => OpenSettings();
            min.Click += (s, e) => WindowState = WindowState.Minimized;
            close.Click += (s, e) => Close();
            rateLink.MouseLeftButtonUp += (s, e) => ShowRates(rateLink, false);

            var grip = Get<Thumb>("Grip");
            grip.DragDelta += (s, e) =>
            {
                double w = card.ActualWidth, h = card.ActualHeight;
                if (w > 0 && h > 0) SetScale(P.Scale * (1 + (e.HorizontalChange / w + e.VerticalChange / h) / 2));
            };
            grip.DragCompleted += (s, e) => { SetLayout(); LimitHeight(); SaveSoon(); };
            PreviewMouseWheel += (s, e) =>
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                SetScale(P.Scale * (e.Delta > 0 ? 1.06 : 1 / 1.06)); SetLayout(); LimitHeight(); SaveSoon(); e.Handled = true;
            };

            saveTimer.Tick += (s, e) => { saveTimer.Stop(); SettingsStore.Save(Settings); };
            timer.Tick += (s, e) => { try { Refresh(); } catch (Exception ex) { SettingsStore.Log("Screen update failed: " + ex); } };
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(SetLayout));
            Loaded += (s, e) => { PlaceWindow(); LimitHeight(); };
            LocationChanged += (s, e) => LimitHeight();
            Hotkey.Pressed += ShowOrHide; HotkeyWorks = Hotkey.Use(Settings.Hotkey); Closed += (s, e) => Hotkey.Dispose();
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) Hide(); };     // lives in the tray until opened again
            Closed += (s, e) => { timer.Stop(); saveTimer.Stop(); if (WindowState == WindowState.Normal) RememberPlace(); SettingsStore.Save(Settings); };

            SourceInitialized += (s, e) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowsChanged);

            Apply();
            timer.Start();
        }

        T Get<T>(string name) where T : class { return (T)card.FindName(name); }

        // ---------------------------------------------------------------- settings to screen

        public void SaveSoon() { saveTimer.Stop(); saveTimer.Start(); }

        // Call after any change to the settings.
        public void Apply()
        {
            Palette.Use(Settings.Theme);
            ((DropShadowEffect)card.Effect).Opacity = Ui.Shadow(0.55);
            Topmost = P.OnTop;
            pin.Foreground = P.OnTop ? Ui.Status("green") : Ui.Hex("#8A93A6");
            pin.ToolTip = P.OnTop ? "Keeping on top (click to stop)" : "Keep on top";
            card.Opacity = P.Opacity / 100.0;
            fade.Foreground = P.Opacity < 100 ? Ui.Status("green") : Ui.Hex("#8A93A6");
            fade.ToolTip = P.Opacity + "% solid (click for " + OpacitySteps[(Array.IndexOf(OpacitySteps, P.Opacity) + 1) % OpacitySteps.Length] + "%)";
            rateLink.Text = "every " + Num(P.PollSeconds) + " s \u25be";
            machine.Text = P.HidePcName ? "" : Environment.MachineName;
            timer.Interval = TimeSpan.FromSeconds(Math.Min(0.5, P.NetSeconds));
            source.Configure(P);
            SetScale(P.Scale);
            SetLayout();
            shape = null;
            Refresh(true);
            LimitHeight();
            SaveSoon();
        }

        // Windows went from dark to light or back. It tells every window, also one that is hidden in the tray.
        IntPtr WindowsChanged(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            const int SettingChange = 0x1A;
            if (message == SettingChange && Settings.Theme == Palette.Windows && l != IntPtr.Zero && Marshal.PtrToStringUni(l) == "ImmersiveColorSet")
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    bool was = Palette.IsLight;
                    Palette.Use(Settings.Theme);
                    if (Palette.IsLight != was) Apply();
                }));
            return IntPtr.Zero;
        }

        // Switching profiles brings its own view with it.
        public void UseProfile(string name) { Settings.Active = name; compact = P.Compact; Apply(); }

        static string Num(double d) { return d.ToString(System.Globalization.CultureInfo.InvariantCulture); }

        void SetScale(double s)
        {
            P.Scale = Math.Round(Math.Max(0.6, Math.Min(1.8, s)), 3);
            zoom.ScaleX = zoom.ScaleY = P.Scale;
        }

        void SetLayout()
        {
            var big = compact ? Visibility.Collapsed : Visibility.Visible;
            card.Width = compact ? CompactWidth : FullWidth;
            body.Margin = compact ? new Thickness(14, 8, 10, 12) : new Thickness(18, 12, 14, 14);
            titleBar.Padding = compact ? new Thickness(14, 6, 6, 6) : new Thickness(18, 10, 10, 10);
            Ui.SizeLogo(logo, compact ? 13 : 16, P.Scale);
            machine.Visibility = compact || P.HidePcName ? Visibility.Collapsed : Visibility.Visible;
            pill.Visibility = big; titleDot.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            footerBar.Visibility = big;
            rowsCard.Padding = compact ? new Thickness(9, 5, 11, 5) : new Thickness(0);
            rowsCard.BorderThickness = new Thickness(compact ? 1 : 0);
            rowsCard.CornerRadius = new CornerRadius(10);
            rowsCard.Background = compact ? Ui.Hex("#181B22") : null;
            foreach (Button b in buttons.Children) { b.Width = compact ? 22 : 27; b.Height = compact ? 24 : 28; }
            shrink.Content = Ui.Res(compact ? "IconFull" : "IconCompact");
            shrink.ToolTip = compact ? "Full view" : "Compact view";
        }

        void LimitHeight()
        {
            if (!IsLoaded) return;
            double room = Screens.WorkArea(this).Height / P.Scale - 28 - titleBar.ActualHeight - (compact ? 20 : 26 + footerBar.ActualHeight + 8);
            room = Math.Max(120, Math.Floor(room));
            if (Math.Abs(scroll.MaxHeight - room) > 1 || double.IsInfinity(scroll.MaxHeight)) scroll.MaxHeight = room;
        }

        // ---------------------------------------------------------------- readings to screen

        void Refresh(bool force = false)
        {
            var snap = source.Latest;
            ShowHealth(snap);
            if (snap == null) return;
            var net = source.Net;
            if (snap != shown || force)
            {
                if (snap != shown && snap.DisplaysOk && Settings.Remember(snap.Displays)) SaveSoon();
                shown = snap;
                all = RowBuilder.All(snap, net, source.Devices, Settings);
                var visible = RowBuilder.Visible(all, P);
                ShowSummary(visible);
                if (!IsVisible && IsLoaded) { shape = null; return; }      // in the tray: nothing to draw
                string now = (AskNow == Ask.No ? "" : "?" + AskNow) + source.Sensors + string.Join("|", visible.Select(r => r.Key + ">" + r.Group)) + Prompts(visible);
                if (now != shape) { Build(visible); shape = now; }
                foreach (var r in visible) views[r.Key].Fill(r);
            }
            else
            {
                RowView v;
                if (net != null && views.TryGetValue("net", out v))
                {
                    var r = RowBuilder.Net(net, P);
                    string custom;
                    if (P.Names.TryGetValue("net", out custom)) { r.Name = custom; r.Short = custom; }
                    if (r.CompactValue == null) r.CompactValue = r.Value;
                    v.Fill(r);
                }
            }
        }

        static string Prompts(List<Row> visible)
        {
            return (visible.Any(r => r.Kind == RowKind.Display && r.Pulse) ? "#d" : "") + (visible.Any(r => r.Kind == RowKind.Ram && r.Pulse) ? "#r" : "");
        }

        void Build(List<Row> visible)
        {
            rows.Children.Clear(); views.Clear();
            string group = null;
            var asked = new HashSet<RowKind>();
            if (AskNow != Ask.No) rows.Children.Add(TemperatureQuestion(AskNow == Ask.Question));
            foreach (var r in visible)
            {
                if (r.Group != group)
                {
                    bool ask = visible.Any(x => x.Group == r.Group && x.Pulse) && asked.Add(r.Kind);
                    if (!compact) rows.Children.Add(GroupHeading(r, group == null, ask));
                    else
                    {
                        if (group != null) rows.Children.Add(new Border { Height = 1, Background = Ui.Hex("#232733"), Margin = new Thickness(0, 4, 0, 4) });
                        if (ask) rows.Children.Add(Prompt(r.Kind, new Thickness(0, 2, 0, 2)));
                    }
                    group = r.Group;
                }
                var v = NewRow(r.Key);
                views[r.Key] = v; rows.Children.Add(v.Root);
            }
            if (visible.Count == 0)
            {
                var t = Ui.Link("Everything is hidden. Choose what to show.", "#AEB5C4", ShowList);
                t.Margin = new Thickness(4, 6, 0, 8); rows.Children.Add(t);
            }
        }

        // Only asks while the readings are off and this PC can show them.
        Ask AskNow { get { return source.Sensors == SensorState.Off ? ask : Ask.No; } }
        public SensorState Sensors { get { return source.Sensors; } }
        public void TurnOnTemperatures() { ask = Ask.No; source.StartSensors(); Refresh(true); }

        // Someone opened the app again while it was running: ask, as on any other opening.
        public void OpenedAgain() { if (source.Sensors == SensorState.Off) ask = Ask.Question; BringBack(); }

        UIElement TemperatureQuestion(bool question)
        {
            if (!question)
            {
                var b = Ui.Button("Turn on temperatures", "Secondary", TurnOnTemperatures);
                b.Margin = new Thickness(0, compact ? 4 : 0, 0, 8); b.ToolTip = "Processor and RAM temperature and case fans. Windows will ask for permission.";
                return b;
            }
            var p = new StackPanel();
            p.Children.Add(Ui.Label("Show processor and RAM temperature and case fans?", 12.5, "#EEF1F6"));
            var why = Ui.Label("This needs admin rights, so Windows will ask you too.", 11.5, "#7D8699"); why.Margin = new Thickness(0, 3, 0, 9); p.Children.Add(why);
            var yes = Ui.Button("Yes", "Primary", TurnOnTemperatures);
            var no = Ui.Button("No", "Secondary", () => { ask = Ask.No; Refresh(true); }); no.Margin = new Thickness(8, 0, 0, 0);
            p.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { yes, no } });
            return new Border { CornerRadius = new CornerRadius(11), Background = Ui.Hex(compact ? "#20242E" : "#181B22"), BorderBrush = Ui.Hex("#2BA97A"), BorderThickness = new Thickness(1), Padding = new Thickness(13, 10, 13, 12), Margin = new Thickness(0, compact ? 5 : 0, 0, 10), Child = p };
        }

        UIElement GroupHeading(Row first, bool top, bool ask)
        {
            var g = new Grid { Margin = new Thickness(4, top ? 0 : 8, 4, 6) };
            var t = Ui.Label(first.Group, 11.5, "#7D8699"); t.FontWeight = FontWeights.SemiBold;
            g.Children.Add(t);
            if (ask) { var p = Prompt(first.Kind, new Thickness(0)); p.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(p); }
            return g;
        }

        StackPanel Prompt(RowKind kind, Thickness margin)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = margin };
            bool ram = kind == RowKind.Ram;
            p.Children.Add(Ui.Label(ram ? "Please confirm your RAM speed" : compact ? "Please confirm your settings" : "Please confirm your expected settings", 11, "#FACC15"));
            var mute = Ui.Link("Mute", "#AEB5C4", () => { if (ram) P.MuteRam = true; else P.MuteDisplays = true; Apply(); });
            mute.Margin = new Thickness(9, 0, 0, 0);
            mute.ToolTip = ram ? "Stop asking, and just show the speed" : "Stop asking, and expect each display's highest refresh rate";
            p.Children.Add(mute);
            return p;
        }

        RowView NewRow(string key)
        {
            var v = new RowView(compact);
            v.Root.MouseRightButtonUp += (s, a) => { a.Handled = true; ShowRowMenu(v.Row); };
            // A left click opens the same menu. It has to start on the row too, and a second click on the same row only closes the menu.
            bool pressed = false;
            v.Root.Cursor = Cursors.Hand;
            v.Root.MouseLeftButtonDown += (s, a) => pressed = v.Row.Key != menuKey || (DateTime.UtcNow - menuClosedAt).TotalMilliseconds > 250;
            v.Root.MouseLeave += (s, a) => pressed = false;
            v.Root.MouseLeftButtonUp += (s, a) => { if (pressed) ShowRowMenu(v.Row); pressed = false; };
            if (!compact) v.Link.MouseLeftButtonUp += (s, a) => { a.Handled = true; if (v.Row.Kind == RowKind.Net) ShowRates(v.Link, true); else OpenExpected(v.Row); };
            if (!compact) v.WarnLink.MouseLeftButtonUp += (s, a) => { a.Handled = true; ConfirmPort(v.Row); };
            return v;
        }

        void ConfirmPort(Row r)
        {
            foreach (var k in Settings.Displays.Where(k => k.Key == r.Key)) k.MotherboardOk = true;
            Apply();
        }

        void ShowSummary(List<Row> visible)
        {
            int bad = visible.Count(r => r.Color == "red" || r.Color == "orange"), ask = visible.Count(r => r.Pulse), warn = visible.Count(r => r.Color == "yellow" && !r.Pulse);
            string color = bad > 0 ? "red" : warn + ask > 0 ? "yellow" : "green";
            pillText.Text = bad > 0 ? bad + (bad == 1 ? " alert" : " alerts") : warn > 0 ? warn + (warn == 1 ? " warning" : " warnings") : ask > 0 ? ask + " to confirm" : "All good";
            pill.Background = Ui.Hex(color == "red" ? "#3A1A1C" : color == "yellow" ? "#3A3214" : "#163626");
            pillText.Foreground = Ui.Status(color); pillDot.Fill = Ui.Dot(color);
            if (!stale) { titleDot.Fill = Ui.Dot(color); RowView.Tip(titleDot, pillText.Text); }
        }

        // Green while readings arrive, red when they stop.
        void ShowHealth(Snapshot snap)
        {
            double age = (DateTime.UtcNow - (snap == null ? started : snap.Time)).TotalSeconds;
            bool old = age > Math.Max(SmallestStale, 3 * P.PollSeconds) + (snap == null ? 20 : 0);
            footer.Text = old ? "Not updating" : snap == null ? "Starting" : "Updating";
            footerDot.Fill = Ui.Dot(old ? "red" : snap == null ? "grey" : "green");
            if (old) { titleDot.Fill = Ui.Dot("red"); RowView.Tip(titleDot, "Not updating"); }
            else if (stale) shown = null;    // came back: redraw everything
            stale = old;
            StatusColor = old || snap == null ? "grey" : RowBuilder.TrayColor(snap, source.Net, Settings);
            if (StatusChanged != null) StatusChanged();
        }

        // ---------------------------------------------------------------- menus

        void ShowRates(UIElement target, bool network)
        {
            var items = new List<Ui.Item> { new Ui.Item { Title = true, Text = network ? "Update network speed every" : "Update every" } };
            foreach (var r in network ? Rates.Net : Rates.Poll)
            {
                double value = r;
                items.Add(new Ui.Item
                {
                    Text = Num(r) + (r == 1 ? " second" : " seconds"), Ticked = r == (network ? P.NetSeconds : P.PollSeconds),
                    Do = () => { if (network) P.NetSeconds = value; else P.PollSeconds = value; Apply(); }
                });
            }
            Ui.Menu(items, target, target == null ? PlacementMode.Mouse : network ? PlacementMode.Bottom : PlacementMode.Top, P.Scale);
        }

        // Compact view has no footer, so the update rate is here too.
        void ShowTitleMenu()
        {
            Ui.Menu(new[]
            {
                new Ui.Item { Text = "Show and hide\u2026", Do = ShowList },
                new Ui.Item { Text = "Update every " + Num(P.PollSeconds) + " s\u2026", Do = () => ShowRates(null, false) },
                new Ui.Item { Text = "Settings\u2026", Do = OpenSettings }
            }, null, PlacementMode.Mouse, P.Scale);
        }

        void ShowRowMenu(Row r)
        {
            var items = new List<Ui.Item> { new Ui.Item { Title = true, Text = r.Name } };
            Action<string, Action> add = (t, a) => items.Add(new Ui.Item { Text = t, Do = a });
            if (r.Warning != null) add("Confirm motherboard port", () => ConfirmPort(r));
            if (r.Kind == RowKind.Display && shown.Displays.Any(d => d.Key == r.Key && d.Active)) add(r.Pulse ? "Confirm settings\u2026" : "Expected settings\u2026", () => OpenExpected(r));
            if (r.Kind == RowKind.Ram) add(r.Pulse ? "Confirm speed\u2026" : "Expected speed\u2026", () => OpenExpected(r));
            if (r.Kind == RowKind.Chip && shown.Chips.Any(c => c.Key == r.Key)) add("Temperature limits\u2026", () => new LimitsDialog(this, shown.Chips.First(c => c.Key == r.Key), r.Name).ShowDialog());
            if (r.Kind == RowKind.Chip && r.Subtitle.StartsWith("Processor") && source.Sensors == SensorState.Off) add("Turn on temperatures\u2026", TurnOnTemperatures);
            if (r.Kind == RowKind.Fan && shown.Fans.Count == 0 && source.Sensors == SensorState.Off) add("Turn on temperatures and case fans\u2026", TurnOnTemperatures);
            if (r.Kind == RowKind.Ram) add("Usage limits\u2026", () => new PairDialog(this, false).ShowDialog());
            if (r.Kind == RowKind.Device && !r.Wired) add("Battery limits\u2026", () => new PairDialog(this, true).ShowDialog());
            if (r.Kind == RowKind.Net) add("Update speed every " + Num(P.NetSeconds) + " s\u2026", () => ShowRates(null, true));
            add("Rename\u2026", () => new RenameDialog(this, r).ShowDialog());
            items.Add(Ui.Item.Line());
            var visible = RowBuilder.Visible(all, P);
            int i = visible.FindIndex(x => x.Key == r.Key);
            if (i > 0) add("Move up", () => { RowBuilder.Move(all, P, r.Key, -1); Apply(); });
            if (i >= 0 && i < visible.Count - 1) add("Move down", () => { RowBuilder.Move(all, P, r.Key, 1); Apply(); });
            add(r.Kind == RowKind.Fan ? "Hide fans" : "Hide", () => { P.Show(r, false); Apply(); });
            if (r.Kind == RowKind.Display && shown.DisplaysOk && shown.Displays.All(d => d.Key != r.Key))
                add("Forget this display", () => { Settings.Displays.RemoveAll(d => d.Key == r.Key); foreach (var p in Settings.Profiles) p.Forget(r.Key); Apply(); });
            menuKey = r.Key;
            Ui.Menu(items, null, PlacementMode.Mouse, P.Scale).Closed += (s, e) => menuClosedAt = DateTime.UtcNow;
        }

        // One switch for each thing found on this PC, and one for all fans.
        public void ShowList()
        {
            if ((DateTime.UtcNow - listClosedAt).TotalMilliseconds < 250) return;     // the click that closed it
            var panel = new StackPanel { Width = 250 };
            var head = Ui.Label("Show and hide", 11, "#7D8699"); head.Margin = new Thickness(8, 6, 8, 4); panel.Children.Add(head);
            string group = null;
            foreach (var r in all.Where(r => r.Kind != RowKind.Fan))
            {
                var row = r;
                if (group != null && r.Group != group) panel.Children.Add(ListLine());
                group = r.Group;
                panel.Children.Add(Ui.Toggle((r.Kind == RowKind.Chip ? r.Short : r.Name) + (r.Wired ? " (wired)" : ""), null, P.IsShown(r), on => { P.Show(row, on); Apply(); }));
            }
            if (group != null) panel.Children.Add(ListLine());
            panel.Children.Add(Ui.Toggle("Fans", null, P.ShowFans, on => { P.ShowFans = on; Apply(); }));
            var view = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Screens.WorkArea(this).Height / P.Scale - 60 };
            var popup = Ui.Panel(view, list, PlacementMode.Bottom, P.Scale);
            popup.Closed += (s, e) => listClosedAt = DateTime.UtcNow;
            popup.IsOpen = true;
        }

        static Border ListLine() { return new Border { Height = 1, Background = Ui.Hex("#2C313D"), Margin = new Thickness(8, 4, 8, 4) }; }

        public void OpenSettings() { if (OwnedWindows.Count == 0) new SettingsWindow(this).ShowDialog(); else OwnedWindows[0].Activate(); }

        void OpenExpected(Row r)
        {
            if (r.Kind == RowKind.Ram) { new RamDialog(this).ShowDialog(); return; }
            var d = shown.Displays.FirstOrDefault(x => x.Key == r.Key && x.Active);
            if (d != null) new DisplayDialog(this, d, r.Name).ShowDialog();
        }

        // ---------------------------------------------------------------- place on screen

        void RememberPlace() { Settings.Left = Math.Round(Left); Settings.Top = Math.Round(Top); }
        void SavePlace() { if (WindowState == WindowState.Normal) { RememberPlace(); SaveSoon(); } }

        void PlaceWindow()
        {
            double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop, w = SystemParameters.VirtualScreenWidth, h = SystemParameters.VirtualScreenHeight;
            if (Settings.Left >= l - 50 && Settings.Left <= l + w - 80 && Settings.Top >= t - 20 && Settings.Top <= t + h - 60) { Left = Settings.Left.Value; Top = Settings.Top.Value; }
            else { var a = SystemParameters.WorkArea; Left = a.Right - ActualWidth - 8; Top = a.Top + 8; }
        }

        public readonly Hotkey Hotkey = new Hotkey();
        public bool HotkeyWorks;

        public void SetHotkey(string text) { Settings.Hotkey = text; HotkeyWorks = Hotkey.Use(text); SaveSoon(); }

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        // From the hotkey: the game or program in use keeps the keyboard.
        void ShowOrHide()
        {
            if (OwnedWindows.Cast<Window>().Any(w => w.IsVisible)) return;      // a settings window is open
            if (IsVisible && WindowState != WindowState.Minimized) { Hide(); return; }
            const int ShowWithoutFocus = 4; const uint NoSizeMoveOrFocus = 0x13;
            ShowActivated = false; Show(); ShowActivated = true;
            var handle = new WindowInteropHelper(this).Handle;
            if (WindowState == WindowState.Minimized) ShowWindow(handle, ShowWithoutFocus);
            SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, NoSizeMoveOrFocus);
            if (!Topmost) SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, NoSizeMoveOrFocus);
            Refresh(true);
        }

        public void BringBack()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Refresh(true); Activate();
            if (!Topmost) { Topmost = true; Topmost = false; }
        }
    }
}
