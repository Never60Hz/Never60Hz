// Remembers which fans have been spinning, so empty connectors are never listed and a real stop can be noticed.
using System.Collections.Generic;

namespace PCMonitor
{
    public class FanTracker
    {
        const int ZeroReadingsToStop = 3;
        readonly HashSet<string> spun = new HashSet<string>();
        readonly Dictionary<string, int> zeros = new Dictionary<string, int>();

        // Returns false when the fan should not be listed: a motherboard connector that has never shown any speed.
        public bool Track(FanReading f)
        {
            if (f.Rpm > 0) { spun.Add(f.Key); zeros[f.Key] = 0; f.Stopped = false; return true; }
            int n; zeros.TryGetValue(f.Key, out n);
            zeros[f.Key] = ++n;
            f.Stopped = spun.Contains(f.Key) && n >= ZeroReadingsToStop;
            return spun.Contains(f.Key) || f.ChipKey != null;
        }
    }
}
