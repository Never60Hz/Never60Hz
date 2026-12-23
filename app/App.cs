// Start-up: one copy at a time, then the window.
using System;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace PCMonitor
{
    public static class App
    {
        const string MutexName = @"Local\" + AppInfo.Id + ".Running", ShowName = @"Local\" + AppInfo.Id + ".Show", QuitName = @"Local\" + AppInfo.Id + ".Quit";

        [STAThread]
        public static int Main(string[] args)
        {
            Func<string, bool> has = a => args.Contains(a, StringComparer.OrdinalIgnoreCase);
            if (has("--quit")) return Quit();
            try { return has("--demo") ? Demo(args) : Run(has("--startup")); }
            catch (Exception ex)
            {
                SettingsStore.Log("Could not start: " + ex);
                MessageBox.Show(AppInfo.Name + " could not start.\n\n" + ex.Message + "\n\nMore details are in %APPDATA%\\" + AppInfo.Id + "\\log.txt", AppInfo.Name);
                return 1;
            }
        }

        static int Run(bool startup)
        {
            bool first;
            using (var mutex = NewMutex(out first))
            using (var show = NewEvent(ShowName))
            using (var quit = NewEvent(QuitName))
            {
                if (!first) { show.Set(); return 0; }
                quit.Reset();
                bool newFile;
                var settings = SettingsStore.Load(out newFile);
                bool admin = Startup.IsAdmin;
                SettingsStore.Log("Started " + Updates.Version + (admin ? " with" : " without") + " administrator permission");
                ShowWindow(settings, new Sampler(admin), startup, show, quit);
                GC.KeepAlive(mutex);
                return 0;
            }
        }

        static int Demo(string[] args)
        {
            SettingsStore.ReadOnly = true;
            bool f; var s = SettingsStore.Load(out f);
            var p = s.Current;
            foreach (var a in args)
            {
                if (a == "compact") p.Compact = true;
                if (a == "confirmed") { p.Monitor("d1").Confirmed = p.Monitor("d2").Confirmed = p.RamConfirmed = true; p.RamExpected = 5600; }
                if (a.StartsWith("scale=")) p.Scale = double.Parse(a.Substring(6), System.Globalization.CultureInfo.InvariantCulture);
                if (a == "fans") p.ShowFans = true;
                if (a == "f") p.Fahrenheit = true;
                if (a == "light") s.Theme = Palette.Light;
                if (a == "windows") s.Theme = Palette.Windows;
            }
            s.Left = s.Top = 20;
            bool asking = args.Contains("ask") || args.Contains("button");
            ShowWindow(s, new DemoSource { Frozen = args.Contains("frozen"), NoFans = args.Contains("nofans"), WrongPort = args.Contains("wrongport"), State = args.Contains("nodriver") ? SensorState.Unavailable : asking ? SensorState.Off : SensorState.On }, args.Contains("button"), null, null);
            return 0;
        }

        static void ShowWindow(Settings settings, ISource source, bool startup, WaitHandle show, WaitHandle quit)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Resources = Ui.Load<ResourceDictionary>("Theme.xaml");
            app.DispatcherUnhandledException += (s, e) => { SettingsStore.Log("Unexpected error: " + e.Exception); e.Handled = true; };
            source.Start();
            var w = new MainWindow(settings, source, startup);
            app.MainWindow = w;
            if (show != null)
                new Thread(() =>
                {
                    while (true)
                    {
                        int which = WaitHandle.WaitAny(new[] { quit, show });
                        w.Dispatcher.BeginInvoke(new Action(() => { if (which == 0) app.Shutdown(); else w.OpenedAgain(); }));
                        if (which == 0) return;
                    }
                }) { IsBackground = true }.Start();
            app.SessionEnding += (s, e) => SettingsStore.Save(settings);
            using (new Tray(w)) app.Run(w);
            source.Stop();
        }

        // ---------------------------------------------------------------- one copy at a time

        // Also open to administrators, so the installer can close a running copy.
        static T Rule<T>(Func<SecurityIdentifier, T> make) { using (var id = WindowsIdentity.GetCurrent()) return make(id.User); }

        static Mutex NewMutex(out bool first)
        {
            var sec = new MutexSecurity();
            sec.AddAccessRule(Rule(u => new MutexAccessRule(u, MutexRights.FullControl, AccessControlType.Allow)));
            sec.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), MutexRights.FullControl, AccessControlType.Allow));
            return new Mutex(true, MutexName, out first, sec);
        }

        static EventWaitHandle NewEvent(string name)
        {
            var sec = new EventWaitHandleSecurity(); bool made;
            sec.AddAccessRule(Rule(u => new EventWaitHandleAccessRule(u, EventWaitHandleRights.FullControl, AccessControlType.Allow)));
            sec.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), EventWaitHandleRights.FullControl, AccessControlType.Allow));
            return new EventWaitHandle(false, EventResetMode.AutoReset, name, out made, sec);
        }

        static bool Running()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(MutexName, MutexRights.Synchronize, out m)) return false;
            m.Dispose(); return true;
        }

        // Asks a running copy to close and waits for it. 0 = nothing is running any more.
        static int Quit()
        {
            EventWaitHandle q;
            if (EventWaitHandle.TryOpenExisting(QuitName, EventWaitHandleRights.Modify, out q)) using (q) q.Set();
            for (int i = 0; i < 50; i++) { if (!Running()) return 0; Thread.Sleep(200); }
            return 1;
        }
    }
}
