// The tray icon: the red N60 circle, with a yellow dot when something is wrong, and a card of readings when pointed at.
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace PCMonitor
{
    public class Tray : IDisposable
    {
        readonly MainWindow main;
        readonly Forms.NotifyIcon icon;
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly DispatcherTimer flash = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        readonly Icon plain = Load("tray-n60.ico"), dotted = Load("tray-n60-warning.ico");
        string color;
        System.Drawing.Point lastSeen;
        int away;
        TrayCard card;

        public Tray(MainWindow main)
        {
            this.main = main;
            var menu = new Forms.ContextMenuStrip { Renderer = new Forms.ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false }, ShowImageMargin = false, Font = new Font("Segoe UI", 9.5f) };
            menu.Items.Add("Open", null, (s, e) => main.BringBack());
            menu.Items.Add("Settings", null, (s, e) => { main.BringBack(); main.Dispatcher.BeginInvoke(new Action(main.OpenSettings)); });
            menu.Items.Add("Exit", null, (s, e) => main.Close());
            menu.Opening += (s, e) => { HideCard(); foreach (Forms.ToolStripItem i in menu.Items) i.ForeColor = MenuColors.Of("#DDE1E8"); };
            icon = new Forms.NotifyIcon { ContextMenuStrip = menu };
            icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) { HideCard(); main.BringBack(); } };
            icon.MouseMove += (s, e) => Hover();
            watch.Tick += (s, e) => Watch();
            flash.Tick += (s, e) => icon.Icon = icon.Icon == dotted ? plain : dotted;
            main.StatusChanged += Recolor;
            Recolor();
            icon.Visible = true;
        }

        void Recolor()
        {
            if (color == main.StatusColor) return;
            color = main.StatusColor;
            icon.Icon = color == "yellow" || color == "flashing" ? dotted : plain;      // "grey", no fresh readings, has no dot either
            flash.IsEnabled = color == "flashing";
        }

        static Icon Load(string name)
        {
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return new Icon(s, Forms.SystemInformation.SmallIconSize);      // each size is its own drawing
        }

        // Windows reports every move over the icon. When the pointer is somewhere it did not report, it has left.
        void Hover()
        {
            lastSeen = Forms.Cursor.Position; away = 0;
            if (card != null || icon.ContextMenuStrip.Visible) return;
            card = new TrayCard(main, lastSeen);
            card.Show();
            watch.Start();
        }

        void Watch()
        {
            var p = Forms.Cursor.Position;
            away = Math.Abs(p.X - lastSeen.X) + Math.Abs(p.Y - lastSeen.Y) > 2 ? away + 1 : 0;
            if (away >= 2) HideCard(); else if (card != null) card.Fill();
        }

        void HideCard()
        {
            watch.Stop();
            if (card != null) { card.Close(); card = null; }
        }

        public void Dispose() { HideCard(); flash.Stop(); icon.Visible = false; icon.Dispose(); plain.Dispose(); dotted.Dispose(); }

        class MenuColors : Forms.ProfessionalColorTable
        {
            public static Color Of(string hex) { return ColorTranslator.FromHtml(Palette.Pick(hex)); }
            static Color Back { get { return Of("#1A1E27"); } }
            static Color Over { get { return Of("#272C38"); } }
            static Color Edge { get { return Of("#2C313D"); } }
            public override Color ToolStripDropDownBackground { get { return Back; } }
            public override Color MenuBorder { get { return Edge; } }
            public override Color MenuItemBorder { get { return Over; } }
            public override Color MenuItemSelected { get { return Over; } }
            public override Color MenuItemSelectedGradientBegin { get { return Over; } }
            public override Color MenuItemSelectedGradientEnd { get { return Over; } }
        }
    }

    public class TrayCard : Window
    {
        readonly MainWindow main;
        readonly System.Drawing.Point at;
        readonly StackPanel rows = new StackPanel();
        readonly System.Collections.Generic.Dictionary<string, RowView> views = new System.Collections.Generic.Dictionary<string, RowView>();
        string shape;

        public TrayCard(MainWindow main, System.Drawing.Point at)
        {
            this.main = main; this.at = at;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true; FontFamily = Ui.Font; Title = AppInfo.Name + " readings"; Left = Top = -10000;
            System.Windows.Media.TextOptions.SetTextFormattingMode(this, System.Windows.Media.TextFormattingMode.Display);
            Content = new Border
            {
                Width = 286, Margin = new Thickness(12), Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(12), Background = Ui.Hex("#181B22"), BorderBrush = Ui.Hex("#2C313D"), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 2, Opacity = Ui.Shadow(0.5) }, Child = rows
            };
            Fill();
            Loaded += (s, e) => PlaceNear(); SizeChanged += (s, e) => { if (IsLoaded) PlaceNear(); };
        }

        public void Fill()
        {
            var list = main.CurrentRows();
            string now = string.Join("|", list.Select(r => r.Key)) + main.StatusColor;
            if (now != shape)
            {
                shape = now; rows.Children.Clear(); views.Clear();
                string group = null;
                foreach (var r in list)
                {
                    if (group != null && r.Group != group) rows.Children.Add(new Border { Height = 1, Background = Ui.Hex("#232733"), Margin = new Thickness(0, 4, 0, 4) });
                    group = r.Group;
                    rows.Children.Add((views[r.Key] = new RowView(true)).Root);
                }
                if (list.Count > 0 && main.StatusColor == "grey") rows.Children.Insert(0, Ui.Label("No fresh readings", 12, "#7D8699"));
                if (list.Count == 0) rows.Children.Add(Ui.Label("Nothing to show yet", 12, "#7D8699"));
            }
            foreach (var r in list) views[r.Key].Fill(r);
        }

        void PlaceNear()
        {
            var t = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var p = t.Transform(new System.Windows.Point(at.X, at.Y));
            var s = Forms.Screen.FromPoint(at).WorkingArea;
            var area = new Rect(t.Transform(new System.Windows.Point(s.Left, s.Top)), t.Transform(new System.Windows.Point(s.Right, s.Bottom)));
            Left = Math.Max(area.Left, Math.Min(p.X - ActualWidth / 2, area.Right - ActualWidth));
            double above = Math.Min(p.Y - ActualHeight - 4, area.Bottom - ActualHeight);
            Top = above >= area.Top ? above : Math.Max(area.Top, p.Y + 16);      // never over the icon itself
        }
    }
}
