// Checks the rules that decide what each row says and which color it gets. Run Tests.exe; exit code 0 means all passed.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using PCMonitor;

static class Tests
{
    static int failed, passed;
    static void Is(string what, object got, object want) { if (Equals(got, want)) passed++; else { failed++; Console.WriteLine("FAIL " + what + ": got " + got + ", want " + want); } }

    static Settings S() { var s = new Settings(); s.Repair(); return s; }
    static DisplayReading D(string key, double hz, double max) { return new DisplayReading { Key = key, Name = "Screen " + key, Connector = "HDMI", Active = true, Hz = hz, MaxHz = max, Width = 2560, Height = 1440 }; }
    static Snapshot Snap(params DisplayReading[] d) { var s = new Snapshot { DisplaysOk = true }; s.Displays.AddRange(d); return s; }
    static List<Row> Rows(Snapshot snap, Settings s, NetReading n = null, params DeviceReading[] d) { return RowBuilder.All(snap, n, d, s); }
    static Row One(Snapshot snap, Settings s, string key) { return Rows(snap, s).First(r => r.Key == key); }

    // "Tests.exe read" prints what the real readers find on this PC.
    static int Read()
    {
        var sampler = new Sampler(Startup.IsAdmin); var p = new Profile { ShowFans = true };
        sampler.Configure(p); sampler.Start(); System.Threading.Thread.Sleep(12000);
        Console.WriteLine(sampler.Diagnostics); sampler.Stop();
        return 0;
    }

    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "read") return Read();
        Sensors(); Displays(); WrongPort(); Chips(); Fans(); Ram(); Net(); Hotkeys(); Devices(); Tray(); Lists(); Saving(); Theme(); Other();
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }

    static void Displays()
    {
        var s = S(); var p = s.Current; var snap = Snap(D("a", 164.98, 165));
        Is("new display pulses", One(snap, s, "a").Pulse, true); Is("new display yellow", One(snap, s, "a").Color, "yellow");
        p.MuteDisplays = true; Is("muted at max", One(snap, s, "a").Color, "green");
        snap.Displays[0].Hz = 60; Is("muted below max", One(snap, s, "a").Color, "red"); Is("muted does not pulse", One(snap, s, "a").Pulse, false);
        p.MuteDisplays = false; p.Monitor("a").Confirmed = true; p.Monitor("a").TargetHz = 60; Is("confirmed 60", One(snap, s, "a").Color, "green");
        p.Monitor("a").InfoOnly = true; snap.Displays[0].Hz = 30; Is("info only", One(snap, s, "a").Color, "grey");
        p.Monitor("a").InfoOnly = false; p.Monitor("a").TargetHz = 0; snap.Displays[0].Hz = 165;
        p.Monitor("a").CheckHdr = true; p.Monitor("a").HdrOn = true; Is("HDR unreadable is not red", One(snap, s, "a").Color, "green");
        snap.Displays[0].Hdr = false; Is("HDR off", One(snap, s, "a").Color, "red");
        Is("unknown rate does not ask", One(Snap(D("z", 0, 0)), S(), "z").Pulse, false);
        s.Displays.Add(new KnownDisplay { Key = "tv", Name = "TV", Connector = "HDMI" }); Is("known TV off", One(snap, s, "tv").Value, "Off"); Is("known TV grey", One(snap, s, "tv").Color, "grey");
        snap.DisplaysOk = false; Is("failed read lists no false Off", Rows(snap, s).Any(r => r.Key == "tv"), false);

        s = S(); s.Current.Monitor(@"\\?\DISPLAY#ABC1234#5&1#{x}").TargetHz = 120;
        s.Remember(new[] { new DisplayReading { Key = @"\\?\DISPLAY#ABC1234#5&1#{x}", Name = "Example" } });
        s.Remember(new[] { new DisplayReading { Key = @"\\?\DISPLAY#ABC1234#5&2#{x}", Name = "Example" } });
        Is("moved port keeps one entry", s.Displays.Count, 1); Is("moved port keeps target", s.Current.Monitor(@"\\?\DISPLAY#ABC1234#5&2#{x}").TargetHz, 120.0);
        s.Remember(new[] { new DisplayReading { Key = @"\\?\DISPLAY#ABC1234#5&2#{x}", Name = "Example" }, new DisplayReading { Key = @"\\?\DISPLAY#ABC1234#5&3#{x}", Name = "Example" } });
        Is("twin monitor is its own entry", s.Displays.Count, 2);
    }

    // One monitor on a PC with these graphics chips: "i" is built into the processor, "c" and "d" are cards.
    static bool? Port(string on, string chips, bool desktop = true, string connector = "HDMI", params DisplayReading[] others)
    {
        var d = D("a", 60, 60); d.Adapter = on; d.Connector = connector;
        Ports.Mark(new[] { d }.Concat(others).ToList(), chips.Select(c => new Adapter { Id = c.ToString(), Integrated = c == 'i' }).ToList(), desktop);
        return d.Motherboard;
    }

    static void WrongPort()
    {
        Is("motherboard with a card", Port("i", "ic"), true); Is("on the card", Port("c", "ic"), false); Is("two cards", Port("d", "cd"), false);
        Is("no card", Port("i", "i"), null); Is("card without built-in graphics", Port("c", "c"), false); Is("laptop", Port("i", "ic", false), null);
        Is("unknown adapter, such as a USB dock", Port("x", "ic"), null); Is("nothing read", Port("i", ""), null); Is("wireless display", Port("i", "ic", true, "Wireless"), null);
        Is("PC with its own screen", Port("i", "ic", true, "HDMI", new DisplayReading { Key = "own", Connector = "Built in", Adapter = "i" }), null);
        Is("tower", Ports.IsDesktop(new[] { 7 }, 1), true); Is("tower, type unknown", Ports.IsDesktop(new[] { 3 }, 0), true); Is("laptop case", Ports.IsDesktop(new[] { 10 }, 2), false); Is("desktop case, mobile type", Ports.IsDesktop(new[] { 3 }, 2), false);
        Is("all-in-one", Ports.IsDesktop(new[] { 13 }, 1), false); Is("mini PC", Ports.IsDesktop(new[] { 35 }, 1), false); Is("case unknown", Ports.IsDesktop(new[] { 2 }, 1), false); Is("no case listed", Ports.IsDesktop(new int[0], 1), false);

        const string board = @"\\?\DISPLAY#ABC1234#5&1#{x}", card = @"\\?\DISPLAY#ABC1234#5&2#{x}";
        var s = S(); var p = s.Current; var d = D(board, 60, 60); var snap = Snap(d); d.Motherboard = true; s.Remember(snap.Displays);
        var r = One(snap, s, board); Is("port warning", r.Warning, "Plugged into motherboard, NOT A GRAPHICS CARD"); Is("port yellow", r.Color, "yellow"); Is("one question at a time", r.Pulse || r.Link != null, false);
        Is("port tray", RowBuilder.TrayColor(snap, null, s), "yellow"); p.Hidden.Add(board); Is("port tray hidden", RowBuilder.TrayColor(snap, null, s), "green"); p.Hidden.Clear();
        d.MaxHz = 165; p.Monitor(board).Confirmed = true; r = One(snap, s, board); Is("low refresh stays red", r.Color, "red"); Is("low refresh keeps the warning", r.Warning != null, true);
        Is("a worse tray status wins", RowBuilder.TrayColor(snap, null, s), RowBuilder.TrayColor(snap, null, p)); d.MaxHz = 60;
        p.Monitor(board).InfoOnly = true; Is("info only still warns", One(snap, s, board).Color, "yellow"); p.Monitor(board).InfoOnly = false;
        d.Active = false; Is("switched off does not warn", One(snap, s, board).Warning, null); d.Active = true;

        s.Displays[0].MotherboardOk = true; Is("confirmed", One(snap, s, board).Warning, null); Is("confirmed green", One(snap, s, board).Color, "green"); Is("confirmed tray", RowBuilder.TrayColor(snap, null, s), "green");
        var js = new JavaScriptSerializer(); s = js.Deserialize<Settings>(js.Serialize(s)); s.Repair(); s.Remember(snap.Displays); Is("confirm is saved", One(snap, s, board).Warning, null);
        s.Profiles.Add(new Profile { Name = "Other" }); s.Active = "Other"; Is("confirm holds in every profile", One(snap, s, board).Warning, null);
        d.Motherboard = null; s.Remember(snap.Displays); d.Motherboard = true; Is("an unsure reading keeps the confirm", One(snap, s, board).Warning, null);
        d.Key = card; d.Motherboard = false; Is("move is saved", s.Remember(snap.Displays), true); Is("moved to the card", One(snap, s, card).Warning, null);
        d.Key = board; d.Motherboard = true; s.Remember(snap.Displays); Is("asks again after moving back", One(snap, s, board).Warning != null, true);
        d = D("b", 60, 60); d.Motherboard = true; snap.Displays.Add(d); s.Displays[0].MotherboardOk = true; s.Remember(snap.Displays);
        Is("confirm is for one monitor", One(snap, s, "b").Warning != null && One(snap, s, board).Warning == null, true);
    }

    static void Sensors()
    {
        var r = SensorReading.Parse("{\"v\":1,\"chips\":[{\"key\":\"/amdcpu/0\",\"temp\":63.5,\"max\":0}],\"ram\":47.5,\"fans\":[{\"key\":\"/f/0\",\"name\":\"Fan #1\",\"rpm\":900},{\"key\":\"/f/1\",\"name\":\"Fan #2\",\"rpm\":0}],\"notes\":\"\"}");
        var snap = Snap(); snap.Chips.Add(new ChipReading { Key = "/amdcpu/0", Name = "AMD Ryzen 5 7600", Max = 95 }); snap.Ram = new RamReading { TotalGb = 16 };
        r.AddTo(snap, new FanTracker());
        Is("helper cpu temperature", snap.Chips[0].Temp, 63.5); Is("helper keeps family max", snap.Chips[0].Max, 95.0); Is("helper ram temperature", snap.Ram.Temp, 47.5);
        Is("helper lists spinning fans only", snap.Fans.Count, 1); Is("helper fan name", snap.Fans[0].Name, "Case fan 1");
        Is("helper nonsense ram", SensorReading.Parse("{\"v\":1,\"ram\":255}").ram, null);
    }

    static ChipReading Gpu(double t) { return new ChipReading { Key = "g", Name = "NVIDIA GeForce RTX 3070", IsGpu = true, Temp = t, Load = 50, Max = 90 }; }

    static void Chips()
    {
        var s = S(); var snap = Snap(); snap.Chips.Add(Gpu(60));
        Is("gpu normal", One(snap, s, "g").Color, "green");
        snap.Chips[0].Temp = 84; Is("gpu red 6 under max", One(snap, s, "g").Color, "red");
        s.Current.Fahrenheit = true; Is("fahrenheit", One(snap, s, "g").Value, "183\u00b0F");
        s.Current.TempLimits["g"] = new double[] { 85, 90, 95 }; Is("own limits", One(snap, s, "g").Color, "green");
        snap.Chips.Add(new ChipReading { Key = "c", Name = "Intel(R) Core(TM) i7-14700K", Load = 12, Max = 100 });
        Is("cpu without temperature shows use", One(snap, s, "c").Value, "12%"); Is("name is tidy", One(snap, s, "c").Name, "Intel Core i7-14700K");
        Is("x3d yellow", RowBuilder.AutoLimits(new ChipReading { Max = 89 })[0], 70.0);
        Is("x3d", HardwareReader.CpuFamilyMax("AMD Ryzen 9 7950X3D"), 89.0); Is("5000", HardwareReader.CpuFamilyMax("AMD Ryzen 5 5600X"), 90.0); Is("other", HardwareReader.CpuFamilyMax("AMD Ryzen 9 9950X"), 95.0);
    }

    static void Fans()
    {
        var t = new FanTracker(); var empty = new FanReading { Key = "e" };
        Is("empty connector never listed", t.Track(empty), false);
        Is("resting gpu fan listed", t.Track(new FanReading { Key = "gf", ChipKey = "g" }), true);
        var f = new FanReading { Key = "f", Rpm = 900 }; Is("spinning listed", t.Track(f), true);
        f.Rpm = 0; t.Track(f); Is("one zero is not a stop", f.Stopped, false); t.Track(f); t.Track(f); Is("three zeros are", f.Stopped, true);
        var s = S(); var snap = Snap(); snap.Chips.Add(Gpu(40)); snap.Fans.Add(new FanReading { Key = "gf", Name = "x", ChipKey = "g", Stopped = true });
        Is("stopped while cool", One(snap, s, "gf").Color, "grey"); snap.Chips[0].Temp = 75; Is("stopped while warm", One(snap, s, "gf").Color, "red");
        Is("fans hidden at first", RowBuilder.Visible(Rows(snap, s), s.Current).Any(r => r.Kind == RowKind.Fan), false);
        s.Current.ShowFans = true; Is("fans shown", RowBuilder.Visible(Rows(snap, s), s.Current).Any(r => r.Kind == RowKind.Fan), true);
        Is("no stand-in next to real fans", Rows(snap, s).Any(r => r.Key == "fans"), false);
        s = S(); snap = Snap(D("a", 60, 60)); snap.Sensors = SensorState.On;
        Is("no fans, switched off", Rows(snap, s).Any(r => r.Kind == RowKind.Fan), false);
        s.Current.ShowFans = true; Is("no fans", One(snap, s, "fans").Value, "Unsupported"); Is("no fans is grey", One(snap, s, "fans").Color, "grey"); Is("no fans row is visible", RowBuilder.Visible(Rows(snap, s), s.Current).Any(r => r.Key == "fans"), true);
        snap.Sensors = SensorState.Unavailable; Is("fans without driver", One(snap, s, "fans").Value, "Needs driver");
        snap.Sensors = SensorState.Off; Is("fans without permission", One(snap, s, "fans").Value, "Needs permission");
        snap.Sensors = SensorState.Starting; Is("fans not read yet", One(snap, s, "fans").Value, "Checking");
        s.Current.Show(One(snap, s, "fans"), false); Is("hiding it switches fans off", s.Current.ShowFans, false);
    }

    static void Ram()
    {
        var s = S(); var p = s.Current; var snap = Snap(); snap.Ram = new RamReading { UsedGb = 8, TotalGb = 32, Speed = 4800 };
        Is("ram asks", One(snap, s, "ram").Pulse, true); Is("ram temperature left out", One(snap, s, "ram").Subtitle.Contains("N/A"), false); snap.Ram.TempOn = true; Is("ram temperature N/A", One(snap, s, "ram").Subtitle.Contains("N/A"), true);
        p.RamConfirmed = true; p.RamExpected = 5600; Is("ram slow", One(snap, s, "ram").Color, "red");
        p.MuteRam = true; Is("ram muted", One(snap, s, "ram").Color, "green");
        snap.Ram.UsedGb = 30; Is("ram full", One(snap, s, "ram").Color, "red");
    }

    static void Hotkeys()
    {
        System.Windows.Input.ModifierKeys m; System.Windows.Input.Key k;
        Is("default hotkey", Hotkey.Parse(Hotkey.Default, out m, out k), true); Is("hotkey round trip", Hotkey.Text(m, k), Hotkey.Default);
        foreach (var ok in new[] { "Ctrl + Shift + 5", "Alt + Shift + Num 7", "Ctrl + F9", "Ctrl + Alt + Page Up" }) { Is("allowed " + ok, Hotkey.Parse(ok, out m, out k), true); Is("same " + ok, Hotkey.Text(m, k), ok); }
        foreach (var bad in new[] { "Ctrl + C", "H", "F5", "Alt + F4", "Ctrl + F12", "", "Ctrl + Alt", "Win + Alt + H", "nonsense", null }) Is("refused " + bad, Hotkey.Parse(bad, out m, out k), false);
        string taken = "";
        var ui = new System.Threading.Thread(() =>
        {
            try
            {
                using (var a = new Hotkey()) using (var b = new Hotkey())
                {
                    taken += a.Use("Ctrl + Shift + F8"); taken += b.Use("Ctrl + Shift + F8"); a.Release(); taken += b.Use("Ctrl + Shift + F8"); taken += b.Use("");
                }
            }
            catch (Exception ex) { taken = ex.ToString(); }
        });
        ui.SetApartmentState(System.Threading.ApartmentState.STA); ui.Start(); ui.Join(); Is("a taken hotkey is noticed", taken, "TrueFalseTrueTrue");
        var s = S(); s.Hotkey = "nonsense"; s.Repair(); Is("bad saved hotkey is off", s.Hotkey, "");
    }

    static void Net()
    {
        // 10 Mbps for 70 seconds, counted every half second, with one burst of 60 Mbps for half a second.
        var h = new NetHistory(); long rx = 5000; double down, up; double[] d, u;
        for (int i = 0; i <= 140; i++) { h.Add(i * 0.5, "a", rx, 0); rx += 625000; }
        h.Speed(0.5, out down, out up); Is("live speed", Math.Round(down, 6), 10.0); Is("no upload", up, 0.0);
        h.Graph(out d, out u); Is("graph length", d.Length, 60); Is("graph full", d.All(x => Math.Abs(x - 10) < 1e-6), true);
        rx += 3125000; h.Add(70.5, "a", rx, 0); h.Speed(0.5, out down, out up); Is("burst shows at once", Math.Round(down, 6), 60.0); h.Graph(out d, out u); Is("burst in the last point", Math.Round(d[59], 6), 60.0);
        h.Add(71, "b", 7, 7); h.Add(71.5, "b", 7, 7); h.Add(72, null, 0, 0); h.Add(72.5, "b", 5, 5); h.Speed(1, out down, out up); Is("new adapter is no jump", down, 0.0);
        h = new NetHistory(); h.Add(100.2, "a", 0, 0); h.Add(103.2, "a", 0, 0); h.Graph(out d, out u); Is("before the start is empty", d.Count(x => !double.IsNaN(x)), 5);
        Is("graph top", NetHistory.Top(new[] { double.NaN, 92.5 }), 100.0); Is("quiet graph top", NetHistory.Top(new[] { 0.01 }), 1.0); Is("graph top round", NetHistory.Top(new[] { 200.0 }), 200.0);
        Is("graph switched off", RowBuilder.Net(new NetReading { Down = d, Up = u }, new Profile { HideGraph = true }).Down, null);
        var p = S().Current; var n = new NetReading { Connected = true, Name = "Home Wi-Fi", Adapter = "Intel", DownMbps = 5.25 };
        Is("net name", RowBuilder.Net(n, p).Name, "Home Wi-Fi"); p.HideNetName = true; var r = RowBuilder.Net(n, p);
        Is("net name hidden", r.Name, "Network"); Is("adapter hidden", r.Subtitle.Contains("Intel"), false);
        n.Offline = true; Is("offline", RowBuilder.Net(n, p).Color, "red");
    }

    static void Devices()
    {
        var list = BatteryClient.Parse("{\"v\":1,\"devices\":[{\"key\":\"m\",\"name\":\"Example mouse\",\"kind\":\"mouse\",\"connection\":\"wireless\",\"percent\":20,\"charging\":false,\"status\":\"ok\",\"readAt\":\"2026-12-21T23:00:00Z\",\"diagnostic\":\"\"},"
            + "{\"key\":\"w\",\"name\":\"Wired\",\"kind\":\"mouse\",\"connection\":\"wired\",\"percent\":null,\"charging\":false,\"status\":\"not_applicable\",\"readAt\":null},"
            + "{\"key\":\"h\",\"name\":\"Example headset\",\"kind\":\"headset\",\"connection\":\"wireless\",\"percent\":null,\"charging\":true,\"status\":\"ok\"}],\"notes\":[\"x\"]}");
        var s = S(); var rows = Rows(Snap(), s, null, list.ToArray());
        Is("battery red", rows[0].Color, "red"); Is("battery value", rows[0].Value, "20%"); Is("read time", list[0].ReadAt.Value.Hour, 23);
        Is("wired hidden", RowBuilder.Visible(rows, s.Current).Any(r => r.Key == "device:w"), false);
        var wired = rows.First(r => r.Key == "device:w"); s.Current.Show(wired, true); Is("wired shown", s.Current.IsShown(wired), true); s.Current.Show(wired, false); Is("wired hidden again", s.Current.IsShown(wired), false);
        Is("charging without level", rows.First(r => r.Key == "device:h").Value, "Charging");

        Func<string, Row> pods = levels => Rows(Snap(), S(), null, BatteryClient.Parse("{\"v\":1,\"devices\":[{\"key\":\"a\",\"name\":\"Example AirPods\",\"kind\":\"headset\",\"connection\":\"bluetooth\",\"status\":\"ok\"," + levels + "}],\"notes\":[]}").ToArray())[0];
        var a = pods("\"percent\":30,\"charging\":false,\"left\":90,\"leftCharging\":false,\"right\":30,\"rightCharging\":false");
        Is("airpods", a.Value, "L 90% \u00b7 R 30%"); Is("airpods compact", a.CompactValue, "L 90%  R 30%"); Is("airpods lowest color", a.Color, "yellow"); Is("airpods detail", a.Detail, "battery");
        a = pods("\"percent\":10,\"charging\":false,\"left\":90,\"leftCharging\":false,\"right\":10,\"rightCharging\":true");
        Is("airpods one charging", a.Color + " " + a.Detail, "green right charging");
        a = pods("\"percent\":0,\"charging\":false,\"left\":null,\"leftCharging\":false,\"right\":0,\"rightCharging\":false");
        Is("airpods one side", a.Value, "L N/A \u00b7 R 0%"); Is("airpods empty", a.Color, "red");
        a = pods("\"percent\":20,\"charging\":true,\"left\":20,\"leftCharging\":true,\"right\":20,\"rightCharging\":true"); Is("airpods charging", a.Color + " " + a.Detail, "green charging");
        a = pods("\"percent\":null,\"charging\":false"); Is("airpods unknown", a.Value + " " + a.Color, "N/A grey");
    }

    static void Tray()
    {
        var s = S(); var p = s.Current; var snap = Snap(D("a", 165, 165), D("b", 60, 60)); var net = new NetReading { Connected = true };
        Is("tray fine", RowBuilder.TrayColor(snap, net, p), "green");
        snap.Displays[0].Hz = 60; Is("tray low refresh", RowBuilder.TrayColor(snap, net, p), "yellow");
        p.Monitor("a").TargetHz = 60; Is("tray at chosen 60", RowBuilder.TrayColor(snap, net, p), "green");
        p.Monitor("a").TargetHz = 0; p.Monitor("a").InfoOnly = true; Is("tray info only", RowBuilder.TrayColor(snap, net, p), "green");
        p.Monitor("a").InfoOnly = false; snap.Displays[0].Active = false; Is("tray switched off", RowBuilder.TrayColor(snap, net, p), "green");
        net.Offline = true; Is("tray offline", RowBuilder.TrayColor(snap, net, p), "yellow"); net.Offline = false;
        snap.Chips.Add(Gpu(80)); Is("tray hot but not red", RowBuilder.TrayColor(snap, net, p), "green"); snap.Chips[0].Temp = 85; Is("tray too hot", RowBuilder.TrayColor(snap, net, p), "flashing");
        net.Offline = true; Is("tray too hot and offline", RowBuilder.TrayColor(snap, net, p), "flashing"); p.Hidden.Add(snap.Chips[0].Key); Is("tray hidden hot chip", RowBuilder.TrayColor(snap, net, p), "yellow"); p.Hidden.Clear(); net.Offline = false;
        snap.Chips.Clear(); snap.Ram = new RamReading { UsedGb = 31, TotalGb = 32 }; Is("tray ignores full ram", RowBuilder.TrayColor(snap, net, p), "green");
        Is("tray no network ever", RowBuilder.TrayColor(snap, null, p), "green");
    }

    static void Lists()
    {
        var s = S(); var p = s.Current; var snap = Snap(D("a", 60, 60), D("b", 60, 60), D("c", 60, 60));
        RowBuilder.Move(Rows(snap, s), p, "c", -1); Is("move up", string.Join("", Rows(snap, s).Select(r => r.Key)), "acb");
        p.Hidden.Add("c"); RowBuilder.Move(Rows(snap, s), p, "b", -1); Is("move past hidden", string.Join("", RowBuilder.Visible(Rows(snap, s), p).Select(r => r.Key)), "ba");
        snap.Displays.Add(D("d", 60, 60)); Is("new row joins", Rows(snap, s).Last().Key, "d");
        p.Names["a"] = "Left"; Is("renamed", One(snap, s, "a").Name, "Left");
    }

    static void Saving()
    {
        var s = S(); var p = s.Current; p.Monitor("a").TargetHz = 120; p.TempLimits["g"] = new double[] { 1, 2, 3 }; p.Hidden.Add("x"); p.Opacity = 33;
        var js = new JavaScriptSerializer(); var t = js.Deserialize<Settings>(js.Serialize(s)); t.Repair();
        Is("monitor saved", t.Current.Monitor("a").TargetHz, 120.0); Is("limits saved", t.Current.TempLimits["g"][2], 3.0); Is("opacity saved", t.Current.Opacity, 33);
        var c = p.Copy("Gaming"); c.Hidden.Clear(); Is("copy is separate", p.Hidden.Count, 1);
        var bad = js.Deserialize<Settings>("{\"Profiles\":[{\"Name\":\"\",\"Scale\":99,\"PollSeconds\":0,\"Hidden\":null,\"Opacity\":7}],\"Active\":\"gone\"}"); bad.Repair();
        Is("repair scale", bad.Current.Scale, 1.0); Is("repair poll", bad.Current.PollSeconds, 2.5); Is("repair active", bad.Active, "Default");
    }

    static void Theme()
    {
        Is("dark at first", S().Theme, "Dark"); var s = S(); s.Theme = "Windows"; var js = new JavaScriptSerializer(); var t = js.Deserialize<Settings>(js.Serialize(s)); t.Repair(); Is("theme saved", t.Theme, "Windows");
        t = js.Deserialize<Settings>("{\"Theme\":\"pink\"}"); t.Repair(); Is("unknown theme", t.Theme, "Dark"); t = js.Deserialize<Settings>("{\"Theme\":null}"); t.Repair(); Is("no theme", t.Theme, "Dark");
        t = js.Deserialize<Settings>("{\"Version\":3,\"Profiles\":[{\"Name\":\"Default\"}]}"); t.Repair(); Is("1.0 settings stay dark", t.Theme, "Dark");
        Is("dark ignores Windows", Palette.WantsLight("Dark", true), false); Is("light ignores Windows", Palette.WantsLight("Light", false), true);
        Is("matches light Windows", Palette.WantsLight("Windows", true), true); Is("matches dark Windows", Palette.WantsLight("Windows", false), false);
        // Every color in the XAML has a light partner. White on a green switch and the black shadow stay.
        foreach (var file in new[] { "Theme.xaml", "Main.xaml", "Logo.xaml", "RowFull.xaml", "RowMini.xaml" })
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(Ui.Text(file), "#[0-9A-Fa-f]{6,8}"))
                if (m.Value != "#FFFFFF" && m.Value != "#000000") Is(m.Value + " in " + file + " has a light color", Palette.Knows(m.Value), true);
        foreach (var theme in new[] { "Dark", "Light" })
        {
            Palette.Use(theme);
            foreach (var ground in new[] { "#181B22", "#111318", "#1A1E27" })
                foreach (var text in new[] { "#EEF1F6", "#C9CED8", "#AEB5C4", "#9AA2B3", "#7D8699", "#34D399", "#FACC15", "#FB923C", "#F87171" })
                    Is(theme + " " + text + " readable on " + ground, Contrast(text, ground) >= 4.5, true);
            foreach (var pair in new[] { "#34D399 #163626", "#FACC15 #3A3214", "#F87171 #3A1A1C", "#0C1F17 #34D399", "#DDE1E8 #272C38" })
                Is(theme + " " + pair + " readable", Contrast(pair.Split(' ')[0], pair.Split(' ')[1]) >= 4.5, true);
        }
        Palette.Use("Dark"); Is("back to dark", Palette.Pick("#111318"), "#111318");
    }

    static double Contrast(string a, string b)
    {
        Func<string, double> bright = hex =>
        {
            var c = System.Drawing.ColorTranslator.FromHtml(Palette.Pick(hex));
            Func<byte, double> f = v => { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        };
        double p = bright(a), q = bright(b);
        return (Math.Max(p, q) + 0.05) / (Math.Min(p, q) + 0.05);
    }

    static void Other()
    {
        Is("redact", Sampler.Redact("on GAMING-PC, C:\\Users\\sam\\x, samsung", "gaming-pc", "sam"), "on (hidden), C:\\Users\\(hidden)\\x, samsung");
        Is("newer", Updates.IsNewer("v3.1.0", "3.0.0"), true); Is("same", Updates.IsNewer("v3.0.0", "3.0.0"), false); Is("first version", Updates.Version, "1.1"); Is("1.0 is current", Updates.Compare("{\"tag_name\":\"v1.0\"}", "1.0").Text, "You have the newest version, 1.0.");
        var next = Updates.Compare("{\"tag_name\":\"v1.1\"}", "1.0"); Is("1.1 file", next.FileName, "Never60Hz-Setup-1.1.exe"); Is("1.1 text", next.Text, "Version 1.1 is available. You have 1.0.");
        Is("1.0.1 file", Updates.Compare("{\"tag_name\":\"v1.0.1\"}", "1.0").FileName, "Never60Hz-Setup-1.0.1.exe"); Is("other tag form isn't installed", Updates.Compare("{\"tag_name\":\"v1.1.0\"}", "1.0").CanInstall, false);
        Is("junk", Updates.IsNewer("latest", "3.0.0"), false);
    }
}
