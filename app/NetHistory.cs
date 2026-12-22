// The last 30 seconds of network traffic: the live speed for the numbers, and a point every half second for the graph.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PCMonitor
{
    public class NetHistory
    {
        public const int Seconds = 30, Points = 60;
        const double Step = (double)Seconds / Points;
        struct Sample { public double At, Down, Up; }     // seconds, and bytes counted since the start
        readonly List<Sample> samples = new List<Sample>();
        string lastId; long lastRx, lastTx;

        // The counters belong to one adapter and start again on another one, so only growth on the same adapter counts.
        // Without a connection the id is null, which counts as no traffic.
        public void Add(double at, string id, long rx, long tx)
        {
            var last = samples.Count > 0 ? samples[samples.Count - 1] : new Sample();
            var s = new Sample { At = at, Down = last.Down, Up = last.Up };
            if (id != null && id == lastId) { s.Down += Math.Max(0, rx - lastRx); s.Up += Math.Max(0, tx - lastTx); }
            if (id != null) { lastId = id; lastRx = rx; lastTx = tx; }
            samples.Add(s);
            while (samples.Count > 2 && samples[1].At < at - Seconds - 2) samples.RemoveAt(0);
        }

        // Speed in Mbps over the given last seconds.
        public void Speed(double over, out double down, out double up)
        {
            down = up = 0;
            if (samples.Count < 2) return;
            var last = samples[samples.Count - 1];
            var from = At(Math.Max(samples[0].At, last.At - over));
            double secs = last.At - from.At;
            if (secs < 0.1) return;
            down = Mbps(last.Down - from.Down, secs); up = Mbps(last.Up - from.Up, secs);
        }

        // One point for each half second, oldest first. Points from before the app started are NaN.
        public void Graph(out double[] down, out double[] up)
        {
            down = Enumerable.Repeat(double.NaN, Points).ToArray(); up = (double[])down.Clone();
            if (samples.Count < 2) return;
            double end = Math.Floor(samples[samples.Count - 1].At / Step) * Step;
            for (int i = 0; i < Points; i++)
            {
                double from = end - (Points - i) * Step;
                if (from < samples[0].At) continue;
                Sample a = At(from), b = At(from + Step);
                down[i] = Mbps(b.Down - a.Down, Step); up[i] = Mbps(b.Up - a.Up, Step);
            }
        }

        // The top of the graph: the next round number above the highest point.
        public static double Top(params double[][] lines)
        {
            double peak = lines.SelectMany(l => l).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
            for (double ten = 1; ; ten *= 10)
                foreach (var step in new[] { 1, 2, 5 })
                    if (peak <= step * ten) return step * ten;
        }

        static double Mbps(double bytes, double secs) { return bytes * 8 / secs / 1e6; }

        Sample At(double at)
        {
            int i = samples.FindIndex(s => s.At >= at);
            if (i <= 0) return samples[i < 0 ? samples.Count - 1 : 0];
            Sample a = samples[i - 1], b = samples[i];
            double part = b.At > a.At ? (at - a.At) / (b.At - a.At) : 1;
            return new Sample { At = at, Down = a.Down + (b.Down - a.Down) * part, Up = a.Up + (b.Up - a.Up) * part };
        }
    }
}
