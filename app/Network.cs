// Live network speed, and disconnects spotted with Windows events and a small ping. Reads only.
using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;

namespace PCMonitor
{
    public class NetworkReader
    {
        public volatile bool PingCheck = true;
        public volatile int FastMs = 500;
        const string PingPrimary = "1.1.1.1", PingBackup = "8.8.8.8";
        const int PingEveryMs = 5000, PingFailsForOffline = 3;
        private Thread thread;
        private volatile bool running;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly object sync = new object();

        // state (guarded by sync)
        private int failStreak;
        private DateTime? firstFail;
        private bool offline;
        private DateTime offlineSince;
        private string verdict = "";
        private DateTime? lastDropAt;
        private TimeSpan lastDropLength;
        private string lastPingInfo = "not checked yet";

        // throughput
        const int CountEveryMs = 500;
        private readonly NetHistory history = new NetHistory();
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        private string lastName = "", lastDesc = "";

        public void Start()
        {
            running = true;
            NetworkChange.NetworkAvailabilityChanged += (s, e) => Kick();
            NetworkChange.NetworkAddressChanged += (s, e) => Kick();
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Start();
            fastThread = new Thread(FastLoop);
            fastThread.IsBackground = true;
            fastThread.Start();
        }

        public void Stop() { running = false; wake.Set(); }

        private void Kick()
        {
            wake.Set();
        }

        public static NetworkInterface Current()
        {
            NetworkInterface best = null;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                IPInterfaceProperties props;
                try { props = ni.GetIPProperties(); } catch { continue; }
                bool hasGw = props.GatewayAddresses.Any(g => g.Address != null &&
                    g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                if (!hasGw) continue;
                if (best == null) best = ni;
                else if (best.NetworkInterfaceType != NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) best = ni;
            }
            return best;
        }

        private static string Gateway(NetworkInterface ni)
        {
            try
            {
                var g = ni.GetIPProperties().GatewayAddresses.FirstOrDefault(x => x.Address != null &&
                    x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
                return g == null ? null : g.Address.ToString();
            }
            catch { return null; }
        }

        private static bool PingOk(string host, int timeout)
        {
            if (string.IsNullOrEmpty(host)) return false;
            try { using (var p = new Ping()) return p.Send(host, timeout).Status == IPStatus.Success; }
            catch { return false; }
        }

        private void GoOffline(DateTime since, string why)
        {
            if (!offline) { offline = true; offlineSince = since; }
            verdict = why;
        }

        private void GoOnline()
        {
            if (offline)
            {
                lastDropAt = offlineSince;
                lastDropLength = DateTime.Now - offlineSince;
            }
            offline = false; failStreak = 0; firstFail = null; verdict = "";
        }

        private void Loop()
        {
            while (running)
            {
                try
                {
                    var ni = Current();
                    lock (sync)
                    {
                        if (ni == null)
                        {
                            GoOffline(DateTime.Now, "no connection (check the cable or Wi-Fi)");
                            lastPingInfo = "link down";
                        }
                        else if (!PingCheck)
                        {
                            GoOnline(); lastPingInfo = "ping check turned off";
                        }
                    }
                    if (ni != null && PingCheck)
                    {
                        bool ok = PingOk(PingPrimary, 1500);
                        string info = PingPrimary + (ok ? " ok" : " failed");
                        if (!ok) { ok = PingOk(PingBackup, 1500); info += ", " + PingBackup + (ok ? " ok" : " failed"); }
                        string why = null;
                        bool needVerdict;
                        lock (sync) needVerdict = !ok && failStreak + 1 >= PingFailsForOffline;
                        if (needVerdict)
                        {
                            string gw = Gateway(ni);
                            bool gwOk = PingOk(gw, 1000);
                            why = gwOk ? "router fine, internet provider down" : "router not answering";
                            info += ", router" + (gwOk ? " ok" : " failed");
                        }
                        lock (sync)
                        {
                                lastPingInfo = info;
                            if (ok) GoOnline();
                            else
                            {
                                failStreak++;
                                if (firstFail == null) firstFail = DateTime.Now;
                                if (failStreak >= PingFailsForOffline) GoOffline(firstFail.Value, why ?? "no internet");
                            }
                        }
                    }
                }
                catch { }
                wake.WaitOne(PingEveryMs);
            }
        }


        private volatile NetReading latest;
        private volatile bool everConnected;
        private Thread fastThread;
        private readonly AutoResetEvent fastWake = new AutoResetEvent(false);

        // null until the first reading, and on a PC that has never had a connection
        public NetReading Latest { get { return latest; } }
        public string Diagnostics { get { lock (sync) return "Network: offline=" + offline + " " + verdict + "  ping: " + lastPingInfo; } }
        public void SetFastMs(int ms) { FastMs = Math.Max(250, ms); fastWake.Set(); }

        private void FastLoop()
        {
            // The graph always counts twice a second. The chosen update rate only sets how often a new reading is shown.
            double next = 0;
            while (running)
            {
                try
                {
                    var r = Compute();
                    if (clock.Elapsed.TotalMilliseconds >= next) { latest = r; next = clock.Elapsed.TotalMilliseconds + FastMs - CountEveryMs / 2; }
                }
                catch { }
                if (fastWake.WaitOne(CountEveryMs)) next = 0;
            }
        }

        private static string Speed(long bps)
        {
            if (bps <= 0) return "";
            return bps >= 1000000000 ? (bps / 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " Gbps link" : (bps / 1e6).ToString("0", CultureInfo.InvariantCulture) + " Mbps link";
        }

        private NetReading Compute()
        {
            var ni = Current();
            var r = new NetReading { Connected = ni != null };
            if (ni != null)
            {
                everConnected = true;
                lastName = ni.Name; lastDesc = ni.Description; r.Link = Speed(ni.Speed);
                var st = ni.GetIPStatistics();
                history.Add(clock.Elapsed.TotalSeconds, ni.Id, st.BytesReceived, st.BytesSent);
            }
            else
            {
                if (!everConnected) return null;
                history.Add(clock.Elapsed.TotalSeconds, null, 0, 0);
            }
            history.Speed(FastMs / 1000.0, out r.DownMbps, out r.UpMbps);
            history.Graph(out r.Down, out r.Up);
            r.Name = lastName; r.Adapter = lastDesc;
            lock (sync)
            {
                r.Offline = offline; r.OfflineSince = offlineSince; r.Verdict = verdict; r.Checking = failStreak > 0;
                if (lastDropAt.HasValue && (DateTime.Now - lastDropAt.Value).TotalHours < 24)
                {
                    r.LastDrop = lastDropAt; r.LastDropMinutes = Math.Max(1, (int)Math.Ceiling(lastDropLength.TotalMinutes));
                }
            }
            return r;
        }
    }
}
