// The network graph: download as a filled area, upload as a line, newest on the right.
using System.Windows;
using System.Windows.Media;

namespace PCMonitor
{
    public class NetGraph : FrameworkElement
    {
        public const string DownColor = "#6E8BF5", UpColor = "#D58CF0";
        readonly Pen DownPen = Line(DownColor, 1.5), UpPen = Line(UpColor, 1.5), Grid = Line("#232833", 1), Edge = Line("#2E3440", 1);
        readonly Brush Back = Ui.Hex("#12151B"), Fill = Ui.Hex("#406E8BF5");      // rows are made again when the theme changes
        double[] down = { }, up = { };
        double top = 1;

        public void Show(double[] down, double[] up, double top) { this.down = down; this.up = up; this.top = top; InvalidateVisual(); }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;
            var box = new Rect(0.5, 0.5, w - 1, h - 1);
            d.DrawRoundedRectangle(Back, null, box, 5, 5);
            d.PushClip(new RectangleGeometry(box, 5, 5));
            for (int i = 1; i < 6; i++) { double x = System.Math.Floor(w * i / 6) + 0.5; d.DrawLine(Grid, new Point(x, 0), new Point(x, h)); }
            double middle = System.Math.Floor(h / 2) + 0.5;
            d.DrawLine(Grid, new Point(0, middle), new Point(w, middle));
            var area = Path(down, w, h, true); if (area != null) d.DrawGeometry(Fill, null, area);
            var line = Path(down, w, h, false); if (line != null) d.DrawGeometry(null, DownPen, line);
            line = Path(up, w, h, false); if (line != null) d.DrawGeometry(null, UpPen, line);
            d.Pop();
            d.DrawRoundedRectangle(null, Edge, box, 5, 5);
        }

        Geometry Path(double[] values, double w, double h, bool closed)
        {
            int first = System.Array.FindIndex(values, v => !double.IsNaN(v));
            if (first < 0 || first > values.Length - 2) return null;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                System.Func<int, Point> at = i => new Point(w * i / (values.Length - 1), h - 2 - (h - 5) * System.Math.Min(1, values[i] / top));
                c.BeginFigure(closed ? new Point(at(first).X, h) : at(first), closed, closed);
                for (int i = closed ? first : first + 1; i < values.Length; i++) c.LineTo(at(i), !closed, true);
                if (closed) c.LineTo(new Point(w, h), false, false);
            }
            g.Freeze();
            return g;
        }

        static Pen Line(string color, double width) { var p = new Pen(Ui.Hex(color), width) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    }
}
