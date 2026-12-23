// One row on screen, in its full or slim form.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;

namespace PCMonitor
{
    public class RowView
    {
        public readonly FrameworkElement Root, Light;
        public readonly TextBlock Link, WarnLink;
        readonly bool compact;
        readonly Ellipse Halo, Dot;
        readonly TextBlock Name, Sub, Value, Detail, BarText, WarnText;
        readonly StackPanel BarRow;
        readonly Border BarFill;
        readonly Border GraphHost;
        readonly FrameworkElement GraphArea, WarnRow;
        readonly TextBlock GraphTop;
        NetGraph graph;
        bool pulsing;
        public Row Row;

        public RowView(bool compact)
        {
            this.compact = compact;
            Root = Ui.Load<FrameworkElement>(compact ? "RowMini.xaml" : "RowFull.xaml");
            Light = Find<FrameworkElement>("Light"); Halo = Find<Ellipse>("Halo"); Dot = Find<Ellipse>("Dot");
            Name = Find<TextBlock>("RName"); Sub = Find<TextBlock>("RSub"); Value = Find<TextBlock>("RValue"); Detail = Find<TextBlock>("RDetail"); Link = Find<TextBlock>("RLink");
            BarRow = Find<StackPanel>("BarRow"); BarFill = Find<Border>("BarFill"); BarText = Find<TextBlock>("BarText");
            GraphHost = Find<Border>("GraphHost"); GraphArea = Find<FrameworkElement>("GraphArea") ?? GraphHost; GraphTop = Find<TextBlock>("GraphTop");
            WarnText = Find<TextBlock>("WarnText"); WarnLink = Find<TextBlock>("WarnLink"); WarnRow = Find<FrameworkElement>("WarnRow") ?? WarnText;
            foreach (var t in new[] { Link, WarnLink }.Where(t => t != null))
            {
                t.MouseEnter += (s, e) => t.TextDecorations = TextDecorations.Underline;
                t.MouseLeave += (s, e) => t.TextDecorations = null;
            }
        }

        T Find<T>(string name) where T : class { return Root.FindName(name) as T; }

        public void Fill(Row r)
        {
            Row = r;
            var brush = Ui.Status(r.Color);
            var value = r.Color == "green" || r.Pulse ? Ui.Hex("#EEF1F6") : r.Color == "grey" ? Ui.Hex("#9AA2B3") : brush;
            Dot.Fill = Halo.Fill = Ui.Light(r.Color, Palette.IsLight); Halo.Opacity = Ui.LightRing(Palette.IsLight);
            if (pulsing != r.Pulse) { pulsing = r.Pulse; Ui.Pulse(Light, r.Pulse); }
            WarnRow.Visibility = r.Warning != null ? Visibility.Visible : Visibility.Collapsed;
            WarnText.Text = compact ? (r.Warning ?? "").Replace(", ", ",\n") : r.Warning ?? ""; WarnText.Foreground = Ui.Status("yellow");
            if (WarnLink != null) WarnLink.Foreground = Ui.Hex("#AEB5C4");
            ShowGraph(r);
            if (compact)
            {
                Name.Text = r.Short;
                int cut = r.CompactValue.IndexOf(" \u00b7 ");
                Value.Inlines.Clear();
                AddText(cut > 0 ? r.CompactValue.Substring(0, cut) : r.CompactValue, value, r.Down != null);
                if (cut > 0) Value.Inlines.Add(new Run(r.CompactValue.Substring(cut)) { Foreground = Ui.Hex("#7D8699"), FontWeight = FontWeights.Normal });
                Tip(Root, string.Join("\n", new[] { r.Name, r.Subtitle, r.Value + "  " + r.Detail, r.BarLabel, r.Tip, r.Pulse || r.Warning != null ? "Click to confirm" : null }.Where(x => !string.IsNullOrWhiteSpace(x))));
                return;
            }
            Name.Text = r.Name; Sub.Text = r.Subtitle;
            Sub.Visibility = string.IsNullOrEmpty(r.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
            Value.Inlines.Clear(); AddText(r.Value, value, r.Down != null);
            Detail.Text = r.Detail;
            Link.Visibility = r.Link == null ? Visibility.Collapsed : Visibility.Visible;
            Link.Text = r.Link ?? ""; Link.Foreground = r.Pulse ? Ui.Status("yellow") : Ui.Hex("#AEB5C4");
            ((FrameworkElement)Detail.Parent).Visibility = r.Detail.Length == 0 && r.Link == null ? Visibility.Collapsed : Visibility.Visible;
            Tip(Root, r.Tip);
            Tip(Name, r.Name != r.DefaultName && r.DefaultName != null ? r.DefaultName : null);
            BarRow.Visibility = r.Bar >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (r.Bar >= 0) { BarFill.Width = Math.Round(120 * r.Bar / 100); BarText.Text = r.BarLabel; }
        }

        // With a graph, the two arrows have the colors of its lines.
        void AddText(string text, System.Windows.Media.Brush brush, bool arrows)
        {
            Value.Foreground = brush;
            if (!arrows) { Value.Inlines.Add(new Run(text)); return; }
            foreach (var part in System.Text.RegularExpressions.Regex.Split(text, "([\u2193\u2191])").Where(x => x.Length > 0))
            {
                var run = new Run(part);
                if (part == "\u2193") run.Foreground = Ui.Hex(NetGraph.DownColor);
                if (part == "\u2191") run.Foreground = Ui.Hex(NetGraph.UpColor);
                Value.Inlines.Add(run);
            }
        }

        void ShowGraph(Row r)
        {
            GraphArea.Visibility = r.Down != null ? Visibility.Visible : Visibility.Collapsed;
            if (r.Down == null) return;
            if (graph == null) GraphHost.Child = graph = new NetGraph();
            double top = NetHistory.Top(r.Down, r.Up);
            graph.Show(r.Down, r.Up, top);
            string label = top >= 1000 ? top / 1000 + " Gbps" : top + " Mbps";
            if (GraphTop != null) GraphTop.Text = label;
            Tip(GraphHost, "The last 30 seconds. The top of the graph is " + label + ".");
        }

        public static void Tip(FrameworkElement e, string text) { if (!Equals(e.ToolTip, text)) e.ToolTip = text; }
    }
}
