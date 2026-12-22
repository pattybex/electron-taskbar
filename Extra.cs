using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

// The smaller widgets. Texts that change have a fixed width, so the bar does not keep changing size.
public partial class Dock
{
    // ---------- timer and stopwatch: kept here, so they run on when the bar is rebuilt ----------
    static int minutes = 25; static DateTime? ends, began; static DateTime rang; static TimeSpan pause = TimeSpan.FromMinutes(25), ran; // pause: what is left while it stands still; ran: before the last start
    static bool awake; readonly double[] history = new double[31]; // CPU, newest last
    [DllImport("kernel32")] static extern uint SetThreadExecutionState(uint s);
    [StructLayout(LayoutKind.Sequential)] struct BIN { public int len; public long bytes, count; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BIN b);

    static readonly string[,] cities = {
        { "Los Angeles", "Pacific Standard Time" }, { "Chicago", "Central Standard Time" }, { "New York", "Eastern Standard Time" }, { "S\u00E3o Paulo", "E. South America Standard Time" }, { "London", "GMT Standard Time" },
        { "Paris", "Romance Standard Time" }, { "Berlin", "W. Europe Standard Time" }, { "Bucharest", "GTB Standard Time" }, { "Istanbul", "Turkey Standard Time" }, { "Dubai", "Arabian Standard Time" }, { "Delhi", "India Standard Time" },
        { "Singapore", "Singapore Standard Time" }, { "Beijing", "China Standard Time" }, { "Seoul", "Korea Standard Time" }, { "Tokyo", "Tokyo Standard Time" }, { "Sydney", "AUS Eastern Standard Time" } };
    static IEnumerable<string> CityNames { get { return Enumerable.Range(0, cities.GetLength(0)).Select(i => cities[i, 0]); } }
    public static DateTime TimeIn(string city, DateTime utc)
    {
        int i = CityNames.ToList().IndexOf(city); if (i < 0) i = 2;
        return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(cities[i, 1]));
    }
    public static string Span(TimeSpan t) { return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds) : string.Format("{0}:{1:00}", t.Minutes, t.Seconds); }
    public static string Bytes(double b) { return b >= 1073741824 ? (b / 1073741824).ToString("0.0") + " GB" : b >= 1048576 ? (b / 1048576).ToString("0.0") + " MB" : Math.Round(b / 1024) + " KB"; }

    void Ring() // also while a game has the screen
    {
        if (main != null || ends == null || DateTime.Now < ends) return;
        ends = null; pause = TimeSpan.FromMinutes(minutes); rang = DateTime.Now; System.Media.SystemSounds.Exclamation.Play();
        foreach (var d in All) if (d.away == 1) { d.Go(0); d.greet = DateTime.Now.AddSeconds(6); }
    }
    void Menu(FrameworkElement at, Func<List<MenuItem>> entries) { at.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { OpenMenu(at, entries()); e.Handled = true; }; }

    public static bool HasBattery { get { return (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0; } }

    static void Line(Surface on, double[] v, int skip, Brush ink) // how something went lately, 0..1; skip: the first ones are not known yet
    {
        double h = on.Height; var p = v.Select((x, i) => new Point(i * on.Width / (v.Length - 1), h - 2 - x * (h - 4))).Skip(skip).ToArray(); if (p.Length < 2) { on.Paint(dc => dc.DrawEllipse(ink, null, new Point(on.Width - 2, h - 3), 1.5, 1.5)); return; }
        Func<bool, Geometry> shape = delegate(bool fill)
        {
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], fill, false); c.PolyLineTo(p, !fill, true); if (fill) { c.LineTo(new Point(on.Width, h), false, false); c.LineTo(new Point(p[0].X, h), false, false); } }
            return Goo.Ice(g);
        };
        var pen = Goo.Ice(new Pen(ink, 1.6) { LineJoin = PenLineJoin.Round }); var soft = ink.Clone(); soft.Opacity = .2;
        on.Paint(delegate(DrawingContext dc) { dc.DrawGeometry(soft, null, shape(true)); dc.DrawGeometry(null, pen, shape(false)); });
    }
    static void Dial(Surface on, double share, double open, double thick) // a ring that fills up clockwise; open: the gap at the bottom, in degrees
    {
        double r = on.Width / 2 - thick / 2, c = on.Width / 2, all = 360 - open, from = 90 + open / 2; Func<double, Point> at = d => new Point(c + r * Math.Cos(d * Math.PI / 180), c + r * Math.Sin(d * Math.PI / 180));
        Func<double, Geometry> arc = delegate(double to) { var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(at(from), false, false); x.ArcTo(at(from + to), new Size(r, r), 0, to > 180, SweepDirection.Clockwise, true, false); } return g; };
        Func<string, Pen> pen = b => new Pen((Brush)Application.Current.Resources[b], thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        on.Paint(delegate(DrawingContext dc) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, on.Width, on.Height)); dc.DrawGeometry(null, pen("TrackBrush"), arc(Math.Min(359.9, all))); if (share > .004) dc.DrawGeometry(null, pen("AccentBrush"), arc(Math.Min(359.9, all * Goo.Clamp(share)))); });
    }
    static bool Copy(string text) { for (int i = 0; i < 6; i++) try { Clipboard.SetDataObject(text, true); return true; } catch (ExternalException) { System.Threading.Thread.Sleep(15); } return false; } // another program can have it open just now
    static Color? picked; static readonly Brush sip = Goo.Ice(new LinearGradientBrush(Color.FromRgb(120, 208, 255), Color.FromRgb(36, 132, 246), 90));
    public static readonly Dictionary<string, int[]> Feasts = new Dictionary<string, int[]> { { "New Year", new[] { 1, 1 } }, { "Valentine's Day", new[] { 2, 14 } }, { "First day of summer", new[] { 6, 21 } }, { "Halloween", new[] { 10, 31 } }, { "Christmas", new[] { 12, 25 } } };
    public static KeyValuePair<string, DateTime> Due(string what, DateTime today) // the next time that day comes round; a day of one's own that is over gives way to the new year
    {
        DateTime d; int cut = what.IndexOf('|'); if (cut > 0 && DateTime.TryParseExact(what.Substring(0, cut), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d >= today) return new KeyValuePair<string, DateTime>(what.Substring(cut + 1), d);
        if (!Feasts.ContainsKey(what)) what = "New Year"; d = new DateTime(today.Year, Feasts[what][0], Feasts[what][1]); return new KeyValuePair<string, DateTime>(what, d < today ? d.AddYears(1) : d);
    }

    bool Extra(Widget w, string id, bool preview, double h, double f)
    {
        var a = Text("", f * 1.15, true, "TextBrush"); var b = Text("", f, false, "SubBrush");
        Func<string, FrameworkElement> icon = g => Glyph(g, h * .38);
        Func<FrameworkElement, double, string, Action, FrameworkElement> two = delegate(FrameworkElement pic, double width, string name, Action click) { a.Width = b.Width = width * f / 11; return w.View = Tile(Pair(pic, a, b), name, click); };
        Func<double, Border> level = delegate(double width) // a small bar; its child is the filled part
        {
            var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left }; fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var track = new Border { Child = fill, Width = width, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left }; track.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
            return track;
        };
        switch (id)
        {
            case "zone":
                Action pick = delegate { OpenMenu(w.View, CityNames.Select(c => Entry(c + "   " + TimeIn(c, DateTime.UtcNow).ToString("t"), delegate { S.Zone = c; WidgetsChanged(); })).ToList()); };
                two(icon("\uE774"), 66, "World clock (click to choose a city)", pick);
                w.Update = delegate { a.Text = TimeIn(S.Zone, DateTime.UtcNow).ToString("t"); b.Text = S.Zone; };
                return true;
            case "timer":
                two(icon("\uE823"), 56, "Timer (click to start, right-click for the time)", delegate { if (ends == null) ends = DateTime.Now + pause; else { pause = ends.Value - DateTime.Now; ends = null; } w.Update(); });
                Menu(w.View, () => new[] { 1, 5, 10, 15, 25, 45, 60 }.Select(m => Entry(m == 1 ? "1 minute" : m + " minutes", delegate { minutes = m; ends = null; pause = TimeSpan.FromMinutes(m); w.Update(); })).ToList());
                w.Second = w.Update = delegate
                {
                    var t = ends == null ? pause : ends.Value - DateTime.Now; a.Text = Span(TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(t.TotalSeconds))));
                    b.Text = ends != null ? "Running" : DateTime.Now < rang.AddMinutes(1) ? "Time is up" : pause.TotalMinutes == minutes ? "Timer" : "Paused";
                };
                return true;
            case "stopwatch":
                two(icon("\uE916"), 56, "Stopwatch (click to start or stop, right-click to clear)", delegate { if (began == null) began = DateTime.Now; else { ran += DateTime.Now - began.Value; began = null; } w.Update(); });
                w.View.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ran = TimeSpan.Zero; if (began != null) began = DateTime.Now; w.Update(); };
                w.Second = w.Update = delegate { a.Text = Span(ran + (began == null ? TimeSpan.Zero : DateTime.Now - began.Value)); b.Text = began != null ? "Running" : ran == TimeSpan.Zero ? "Stopwatch" : "Stopped"; };
                return true;
            case "note":
                a.TextTrimming = TextTrimming.CharacterEllipsis;
                w.View = Open(Pair(icon("\uE70B"), a, b), id, "Note", "note", preview); a.Width = b.Width = 104;
                w.Update = delegate { var l = S.Note.Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList(); a.Text = l.Count == 0 ? "Empty note" : l[0]; b.Text = l.Count < 2 ? "Click to write" : l[1]; };
                b.TextTrimming = TextTrimming.CharacterEllipsis;
                return true;
            case "graph":
                var line = new Surface { Width = 84, Height = h * .62, VerticalAlignment = VerticalAlignment.Center };
                b.Text = "CPU"; a.Width = b.Width = 32 * f / 11;
                w.View = Open(Pair(line, a, b), id, "CPU graph", "system", preview); if (!preview) line.Margin = new Thickness(6, 0, 4, 0);
                w.Update = delegate
                {
                    a.Text = Math.Round(Cpu * 100) + "%"; Line(line, history, 0, (Brush)Application.Current.Resources["AccentBrush"]);
                };
                return true;
            case "net":
                two(icon("\uE968"), 74, "Internet speed", delegate { Apps.Launch("ms-settings:network-status", "Network settings"); });
                long down = -1, up = 0; var at = DateTime.UtcNow; bool busy = false; a.FontSize = b.FontSize = f * 1.05; a.Text = "\u2193 0 KB/s"; b.Text = "\u2191 0 KB/s";
                if (!preview) w.Update = delegate
                {
                    if (busy) return; busy = true;
                    Task.Run(delegate
                    {
                        long d = 0, u = 0; // only real connections: the virtual ones would count the same bytes again
                        try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) if (n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0) { var s = n.GetIPStatistics(); d += s.BytesReceived; u += s.BytesSent; } } catch (NetworkInformationException) { }
                        Dispatcher.BeginInvoke((Action)delegate
                        {
                            double secs = Math.Max(.1, (DateTime.UtcNow - at).TotalSeconds); at = DateTime.UtcNow; busy = false;
                            if (down >= 0) { a.Text = "\u2193 " + Bytes(Math.Max(0, d - down) / secs) + "/s"; b.Text = "\u2191 " + Bytes(Math.Max(0, u - up) / secs) + "/s"; }
                            down = d; up = u;
                        });
                    });
                };
                return true;
            case "disk":
                two(icon("\uEDA2"), 78, "Drive C", delegate { Apps.Launch("ms-settings:storagesense", "Storage settings"); });
                var room = level(a.Width); ((Panel)b.Parent).Children.Add(room); b.Visibility = Visibility.Collapsed; room.Margin = new Thickness(0, 4, 0, 0);
                w.Update = delegate { var c = new DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)); a.Text = c.TotalFreeSpace / 1073741824 + " GB free"; ((Border)room.Child).Width = room.Width * (1 - (double)c.TotalFreeSpace / c.TotalSize); };
                return true;
            case "battery":
                var cell = new Surface { Width = h * .62, Height = h * .34, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                two(cell, 74, "Battery", delegate { Apps.Launch("ms-settings:batterysaver", "Battery settings"); });
                w.Update = delegate
                {
                    var p = System.Windows.Forms.SystemInformation.PowerStatus; double full = Goo.Clamp(p.BatteryLifePercent); bool plug = p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online; int s = p.BatteryLifeRemaining;
                    a.Text = Math.Round(full * 100) + "%"; b.Text = plug ? full > .99 ? "Charged" : "Plugged in" : s > 0 ? string.Format("{0} h {1} min", s / 3600, s / 60 % 60) : "On battery";
                    var ink = (Brush)Application.Current.Resources["TextBrush"]; var fill = full < .2 && !plug ? B("#FF453A") : (Brush)Application.Current.Resources["AccentBrush"]; double cw = cell.Width - 3, ch = cell.Height;
                    cell.Paint(delegate(DrawingContext dc) { dc.DrawRoundedRectangle(null, new Pen(ink, 1.3), new Rect(.7, .7, cw - 1.4, ch - 1.4), 3.5, 3.5); dc.DrawRoundedRectangle(ink, null, new Rect(cw + .6, ch * .32, 2, ch * .36), 1, 1); dc.DrawRoundedRectangle(fill, null, new Rect(2.8, 2.8, Math.Max(2, (cw - 5.6) * full), ch - 5.6), 2, 2); });
                };
                return true;
            case "volume":
                var speaker = Glyph("\uE767", h * .38); a.Width = 34 * f / 11; a.TextAlignment = TextAlignment.Right;
                var loud = level(64); loud.VerticalAlignment = VerticalAlignment.Center; var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 10, 0) };
                row.Children.Add(speaker); row.Children.Add(loud); row.Children.Add(a);
                w.View = Tile(row, "Volume (scroll to change, click to mute)", delegate { Audio.Mute(false, Audio.Muted(false) == false); w.Update(); });
                w.View.MouseWheel += delegate(object o, MouseWheelEventArgs e) { Audio.Volume = Math.Max(0, Math.Min(100, Audio.Volume + (e.Delta > 0 ? 2 : -2))); w.Update(); };
                w.Update = delegate { double v = Audio.Volume; bool off = Audio.Muted(false) == true; a.Text = v + "%"; ((Border)loud.Child).Width = 64 * v / 100; loud.Opacity = off ? .4 : 1; speaker.Text = off ? "\uE74F" : "\uE767"; };
                return true;
            case "mic":
                var mic = icon("\uE720");
                two(mic, 40, "Microphone (click to mute)", delegate { Audio.Mute(true, Audio.Muted(true) == false); w.Update(); });
                w.Update = delegate { bool? off = Audio.Muted(true); a.Text = "Mic"; b.Text = off == null ? "None" : off.Value ? "Muted" : "On"; mic.Opacity = off == false ? 1 : .4; };
                return true;
            case "awake":
                var cup = icon("\uEC32");
                two(cup, 74, "Keep the PC awake", delegate { awake = !awake; SetThreadExecutionState(awake ? 0x80000003 : 0x80000000); w.Update(); });
                w.Update = delegate { a.Text = "Keep awake"; b.Text = awake ? "On" : "Off"; cup.Opacity = awake ? 1 : .4; };
                return true;
            case "bin":
                two(icon("\uE74D"), 74, "Recycle Bin", delegate { Apps.Launch("shell:RecycleBinFolder", "Recycle Bin"); });
                int beats = 0; a.Text = "Recycle Bin"; b.Text = "Empty";
                w.Update = delegate
                {
                    if (beats++ % 8 == 0) Task.Run(delegate { var q = new BIN(); q.len = Marshal.SizeOf(q); if (SHQueryRecycleBin(null, ref q) == 0) Dispatcher.BeginInvoke((Action)delegate { b.Text = q.count == 0 ? "Empty" : Bytes(q.bytes); }); });
                };
                return true;
            case "waves":
                const double step = 6.5; var bars = new Surface { Width = Waves.Count * step - 2.5, Height = h * .62, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) }; var shown = new double[Waves.Count];
                Action dance = delegate { var ink = (Brush)Application.Current.Resources["AccentBrush"]; bars.Paint(delegate(DrawingContext dc) { for (int i = 0; i < shown.Length; i++) { double tall = 4 + (bars.Height - 4) * shown[i]; dc.DrawRoundedRectangle(ink, null, new Rect(i * step, (bars.Height - tall) / 2, 4, tall), 2, 2); } }); };
                w.View = Open(bars, id, "Sound waves (click for the volume mixer)", "mixer", preview);
                if (preview) { for (int i = 0; i < shown.Length; i++) shown[i] = .12 + .8 * Math.Abs(Math.Sin(i * 1.9) * Math.Cos(i * .23)); dance(); return true; }
                dance(); var clock = System.Diagnostics.Stopwatch.StartNew(); double seen = 0; DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; // not Loop: that would draw 240 times a second for as long as the music plays
                beat.Tick += delegate
                {
                    double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.1, now - seen); seen = now; bool any = false;
                    for (int i = 0; i < shown.Length; i++) { double to = Waves.Level[i], was = shown[i]; shown[i] += (to - was) * (1 - Math.Exp(-dt / (to > was ? .03 : .15))); if (shown[i] < .004) shown[i] = 0; any |= shown[i] != was; }
                    if (any) dance(); else if (!Waves.Playing) beat.Stop(); if (away != 0 || gone || !bars.IsVisible) beat.Stop();
                };
                w.Wave = delegate { if (!beat.IsEnabled) { seen = clock.Elapsed.TotalSeconds; beat.Start(); } };
                w.Update = delegate { Waves.Want(); if (Waves.Playing) w.Wave(); };
                return true;
            case "mixer": w.View = Open(icon("\uE9E9"), id, "Volume mixer", "mixer", preview); return true;
            case "output":
                var jack = Glyph("\uE7F5", h * .38); int looks = 0; a.TextTrimming = b.TextTrimming = TextTrimming.CharacterEllipsis; a.Text = "Speakers"; b.Text = "Sound output";
                Action<List<Audio.Output>> told = delegate(List<Audio.Output> all)
                {
                    var o = all.FirstOrDefault(x => x.Now); if (o == null) { a.Text = "No sound"; b.Text = "Nothing plugged in"; return; }
                    int cut = o.Name.IndexOf(" ("); a.Text = cut > 0 ? o.Name.Substring(0, cut) : o.Name; b.Text = cut > 0 ? o.Name.Substring(cut + 2).TrimEnd(')') : "Sound output";
                    jack.Text = o.Name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 ? "\uE7F6" : System.Text.RegularExpressions.Regex.IsMatch(o.Name, "hdmi|display|monitor|tv", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "\uE7F4" : "\uE7F5";
                };
                Action<Func<List<Audio.Output>>, Action<List<Audio.Output>>> ask = delegate(Func<List<Audio.Output>> get, Action<List<Audio.Output>> use) { Task.Run(delegate { try { var all = get(); Dispatcher.BeginInvoke((Action)delegate { if (!gone) use(all); }); } catch (Exception e) { App.Log(e); } }); };
                two(jack, 92, "Sound output (click to choose)", delegate { ask(Audio.Outputs, all => OpenMenu(w.View, all.Select(o => Entry((o.Now ? "\u2713  " : "     ") + o.Name, delegate { ask(delegate { Audio.Use(o.Id); return Audio.Outputs(); }, told); })).ToList())); });
                if (!preview) w.Update = delegate { if (looks++ % 3 == 0) ask(Audio.Outputs, told); };
                return true;
            case "gpu":
                var dial = new Surface { Width = h * .58, Height = h * .58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) }; bool reading = false;
                Action<Gpu.Reading> show = delegate(Gpu.Reading r) { a.Text = r == null ? "-" : Math.Round(r.Load) + "%"; b.Text = r == null || r.Temp < 0 ? "GPU" : "GPU " + r.Temp + "\u00B0"; Dial(dial, r == null ? 0 : r.Load / 100, 90, 3.4); };
                a.Width = b.Width = 46 * f / 11; w.View = Open(Pair(dial, a, b), id, "Graphics card", "system", preview); show(preview ? new Gpu.Reading { Load = 42, Temp = 56 } : null);
                if (!preview) w.Update = delegate { if (reading) return; reading = true; Task.Run(delegate { Gpu.Reading r = null; try { r = Gpu.Read(); } catch (Exception e) { App.Log(e); } Dispatcher.BeginInvoke((Action)delegate { reading = false; show(r); }); }); };
                return true;
            case "ping":
                var trace = new Surface { Width = 62, Height = h * .62, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) }; var times = new double[24]; int known = preview ? 24 : 0; bool asking = false; // 200 ms is the top of it
                a.Width = b.Width = 44 * f / 11; w.View = Tile(Pair(trace, a, b), "Ping: how long the internet takes to answer", delegate { Apps.Launch("ms-settings:network-status", "Network settings"); }); a.Text = preview ? "18 ms" : "..."; b.Text = "Ping";
                Action<long> got = delegate(long ms)
                {
                    a.Text = ms < 0 ? "Lost" : ms + " ms"; b.Text = ms < 0 ? "No answer" : "Ping"; Array.Copy(times, 1, times, 0, times.Length - 1); times[times.Length - 1] = ms < 0 ? 1 : Math.Min(1, ms / 200.0); known = Math.Min(times.Length, known + 1);
                    Line(trace, times, times.Length - known, B(ms < 0 || ms >= 120 ? "#FF453A" : ms >= 60 ? "#F0A020" : "#34C759"));
                };
                if (preview) { for (int i = 0; i < 24; i++) times[i] = .16 + .1 * Math.Sin(i * 1.7) + (i == 9 ? .5 : 0); got(18); return true; }
                w.Update = async delegate
                {
                    if (asking) return; asking = true; long ms = -1;
                    try { using (var p = new Ping()) { var r = await p.SendPingAsync("1.1.1.1", 1500); if (r.Status == IPStatus.Success) ms = r.RoundtripTime; } } catch (PingException) { } catch (InvalidOperationException) { } // no internet at the moment
                    asking = false; got(ms);
                };
                return true;
            case "todo":
                var pie = new Surface { Width = h * .52, Height = h * .52, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) }; a.TextTrimming = b.TextTrimming = TextTrimming.CharacterEllipsis; a.Width = b.Width = 96 * f / 11;
                w.View = Open(Pair(pie, a, b), id, "To-do list", "todo", preview);
                w.Update = delegate
                {
                    var open = S.Todos.Where(x => !x.Done).ToList(); int all = S.Todos.Count; a.Text = all == 0 ? "To-do" : open.Count == 0 ? "All done" : open.Count + " to do"; b.Text = all == 0 ? "Click to add" : open.Count == 0 ? all + " finished" : open[0].Text;
                    Dial(pie, all == 0 ? 0 : (double)(all - open.Count) / all, 0, 3.2);
                };
                return true;
            case "pick":
                var chip = new Border { Width = h * .42, Height = h * .42, CornerRadius = new CornerRadius(h * .12), BorderThickness = new Thickness(1.5), Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; chip.SetResourceReference(Border.BorderBrushProperty, "SubBrush");
                two(chip, 70, "Colour picker (click, then click anywhere on the screen)", delegate { Picker.Open(scr, PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11, delegate(Color c) { picked = c; Copy(Picker.Hex(c)); Fresh("pick"); }); });
                Menu(w.View, delegate { var c = picked ?? Colors.White; return new[] { Picker.Hex(c), "rgb(" + c.R + ", " + c.G + ", " + c.B + ")" }.Select(t => Entry("Copy " + t, delegate { Copy(t); })).ToList(); });
                w.Update = delegate { var c = picked; a.Text = c == null ? "Pick" : Picker.Hex(c.Value); b.Text = c == null ? "Colour picker" : "Copied"; chip.Background = c == null ? (Brush)Goo.Ice(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(255, 69, 58), 0), new GradientStop(Color.FromRgb(255, 214, 10), .35), new GradientStop(Color.FromRgb(52, 199, 89), .65), new GradientStop(Color.FromRgb(10, 132, 255), 1) }, 45)) : Goo.Ice(new SolidColorBrush(c.Value)); };
                return true;
            case "count":
                var ring = new Surface { Width = h * .52, Height = h * .52, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) }; a.TextTrimming = b.TextTrimming = TextTrimming.CharacterEllipsis;
                two(ring, 82, "Countdown (click to choose the day)", delegate
                {
                    Action<string> to = v => { S.Count = v; Save(); Fresh("count"); }; string from = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var all = Feasts.Keys.OrderBy(k => Due(k, DateTime.Today).Value).Select(k => Entry((S.Count == k ? "\u2713  " : "     ") + k, delegate { to(k); })).ToList();
                    foreach (var e in S.Events.Where(e => string.CompareOrdinal(e.Key, from) >= 0).OrderBy(e => e.Key, StringComparer.Ordinal).SelectMany(e => e.Value.Select(x => e.Key + "|" + x)).Take(8)) { var it = e; all.Add(Entry((S.Count == it ? "\u2713  " : "     ") + it.Substring(11), delegate { to(it); })); }
                    all.Add(Entry("     Another day: write it in the calendar", delegate { Toggle("calendar"); })); OpenMenu(w.View, all);
                });
                w.Update = delegate { var due = Due(S.Count, DateTime.Today); int days = (due.Value - DateTime.Today).Days; a.Text = days == 0 ? "Today" : days == 1 ? "1 day" : days + " days"; b.Text = due.Key; Dial(ring, 1 - Math.Min(days, 365) / 365.0, 0, 3.2); };
                return true;
            case "water":
                var cup1 = new Surface { Width = h * .4, Height = h * .56, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 5, 0) }; Spring full1 = new Spring(preview ? .6 : -1), slop = new Spring(0); double rolls = 0;
                Action draw = delegate
                {
                    double gw = cup1.Width, gh = cup1.Height, wet = gh - 2 - (gh - 6) * Goo.Clamp(full1.X); var wall = new StreamGeometry(); using (var c = wall.Open()) { c.BeginFigure(new Point(1, 1), true, false); c.LineTo(new Point(gw * .16, gh - 3), true, true); c.ArcTo(new Point(gw * .16 + 2.5, gh - 1), new Size(3, 3), 0, false, SweepDirection.Counterclockwise, true, true); c.LineTo(new Point(gw * .84 - 2.5, gh - 1), true, true); c.ArcTo(new Point(gw * .84, gh - 3), new Size(3, 3), 0, false, SweepDirection.Counterclockwise, true, true); c.LineTo(new Point(gw - 1, 1), true, true); }
                    var sea = new StreamGeometry(); using (var c = sea.Open()) { c.BeginFigure(new Point(0, gh), true, true); for (int i = 0; i <= 12; i++) c.LineTo(new Point(gw * i / 12, wet + 3 * Math.Tanh(slop.X / 3) * (Math.Cos(Math.PI * i / 12) + .4 * Math.Sin(2 * Math.PI * i / 12 + rolls))), false, true); c.LineTo(new Point(gw, gh), false, false); }
                    var edge = Goo.Ice(new Pen(((Brush)Application.Current.Resources["SubBrush"]).CloneCurrentValue(), 1.4) { LineJoin = PenLineJoin.Round }); cup1.Paint(delegate(DrawingContext dc) { if (full1.X > .01) { dc.PushClip(Goo.Ice(wall)); dc.DrawGeometry(sip, null, Goo.Ice(sea)); dc.Pop(); } dc.DrawGeometry(null, edge, wall); });
                };
                Func<double, bool> swirl = delegate(double dt) { bool on = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) on = full1.Step(dt / n, 90, 15) | slop.Step(dt / n, 210, 5.5); rolls += dt * 7; draw(); return on && !gone; };
                Action<int> sipped = delegate(int by) { string now1 = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); S.Drinks = Math.Max(0, (S.DrinkDay == now1 ? S.Drinks : 0) + by); S.DrinkDay = now1; Save(); Fresh("water"); };
                two(cup1, 86, "Water tracker (click for every glass you drink)", delegate { sipped(1); });
                Menu(w.View, () => new[] { Entry("Take one glass off", delegate { sipped(-1); }), Entry("Start again", delegate { sipped(-9999); }) }.Concat(new[] { 6, 8, 10, 12 }.Select(g => Entry((S.DrinkGoal == g ? "\u2713  " : "     ") + g + " glasses a day", delegate { S.DrinkGoal = g; Save(); Fresh("water"); }))).ToList());
                w.Update = delegate
                {
                    int had = preview ? 5 : S.DrinkDay == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? S.Drinks : 0; double level1 = Math.Min(1, (double)had / S.DrinkGoal); a.Text = had + " of " + S.DrinkGoal; b.Text = had >= S.DrinkGoal ? "Goal reached" : "Glasses today";
                    if (full1.To == level1) { if (preview) draw(); return; } bool first = full1.To < 0; full1.To = level1; if (first || !w.View.IsVisible || !SystemParameters.ClientAreaAnimation) { full1.X = level1; draw(); return; } slop.Push(38); Loop.Run(swirl);
                };
                return true;
            case "sun":
                var sky = new Surface { Width = 50, Height = h * .56, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) }; string drawn = null; a.Width = b.Width = 56 * f / 11;
                w.View = Open(Pair(sky, a, b), id, "Sunrise and sunset", "weather", preview);
                w.Update = delegate
                {
                    var x = Forecast; var now1 = x == null ? DateTime.Now : DateTime.Now + x.Ahead; DateTime dawn = x == null ? DateTime.Today.AddHours(7) : x.Sunrise, dusk = x == null ? DateTime.Today.AddHours(19) : x.Sunset; bool light = now1 >= dawn && now1 < dusk, none = x == null && !preview;
                    a.Text = none ? string.IsNullOrWhiteSpace(S.City) ? "Set a city" : "Offline" : (light ? dusk : now1 < dawn || x == null ? dawn : x.Tomorrow).ToString("t"); b.Text = none ? "Sun" : light ? "Sunset" : "Sunrise"; double way1 = Goo.Clamp((now1 - dawn).TotalMinutes / Math.Max(1, (dusk - dawn).TotalMinutes)); string key = light + " " + Math.Round(way1 * 200) + S.Style; if (key == drawn) return; drawn = key;
                    double sw = sky.Width, sh = sky.Height, r = Math.Min(sw / 2 - 4, sh - 9), cx = sw / 2, foot = sh - 4; Func<double, Point> at1 = k => new Point(cx - r * Math.Cos(k * Math.PI), foot - r * Math.Sin(k * Math.PI)); var dim = (Brush)Application.Current.Resources["TrackBrush"]; var gold = B("#FFC93C");
                    Func<double, double, Geometry> arc = delegate(double k0, double k1) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(at1(k0), false, false); c.ArcTo(at1(k1), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true); } return Goo.Ice(g); };
                    sky.Paint(delegate(DrawingContext dc)
                    {
                        dc.DrawLine(new Pen(dim, 1.5), new Point(0, foot), new Point(sw, foot)); dc.DrawGeometry(null, new Pen(dim, 2.2), arc(0, 1)); if (!light) { Weather.Icon(dc, 0, false, new Rect(cx - r * .55, foot - r * .95, r * 1.1, r * 1.1)); return; }
                        if (way1 > .01) dc.DrawGeometry(null, new Pen(gold, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc(0, way1)); dc.DrawEllipse(B("#40FFC93C"), null, at1(way1), 6.5, 6.5); dc.DrawEllipse(gold, null, at1(way1), 3.8, 3.8);
                    });
                };
                return true;
            case "busy":
                var face = new Image { Width = S.IconSize * .8, Height = S.IconSize * .8, Margin = new Thickness(8, 0, 5, 0) }; RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.Linear); a.TextTrimming = b.TextTrimming = TextTrimming.CharacterEllipsis; bool counting = false; int turns = 0;
                two(face, 96, "Busiest app: what uses your PC the most right now (click for Task Manager)", delegate { Apps.Launch("taskmgr.exe", "Task Manager"); }); a.Text = "..."; b.Text = "Busiest app";
                Action<Hog.App> found1 = delegate(Hog.App p) { if (p == null) return; a.Text = p.Name; b.Text = Math.Round(p.Cpu * 100) + "% CPU, " + Bytes(p.Memory); if (p.Path == "") face.Source = null; else Apps.IconInto(new AppEntry { Id = p.Path, Shell = p.Path, Name = p.Name }, face); };
                if (preview) { found1(new Hog.App { Name = "Your game", Cpu = .31, Memory = 3.4e9, Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") }); return true; }
                w.Update = delegate { if (counting || turns++ % 2 != 0) return; counting = true; Task.Run(delegate { Hog.App p = null; try { p = Hog.Read(); } catch (Exception e) { App.Log(e); } Dispatcher.BeginInvoke((Action)delegate { counting = false; if (!gone) found1(p); }); }); };
                return true;
            case "bright":
                var bulb = Glyph("\uE706", h * .38); a.Width = 36 * f / 11; a.TextAlignment = TextAlignment.Right; var beam = level(64); beam.VerticalAlignment = VerticalAlignment.Center; var line1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 10, 0) };
                line1.Children.Add(bulb); line1.Children.Add(beam); line1.Children.Add(a); int lit = preview ? 70 : -1, sent = -1; bool sending = false, known1 = preview; var asked = DateTime.MinValue; var spot = new Native.POINT { X = scr.X + scr.Width / 2, Y = scr.Y + scr.Height / 2 };
                Action see = delegate { a.Text = lit < 0 ? known1 ? "None" : "..." : lit + "%"; Ease((FrameworkElement)beam.Child, 64 * Math.Max(0, lit) / 100.0); line1.Opacity = lit < 0 && known1 ? .5 : 1; };
                Action send = null; send = delegate { if (sending || lit == sent) return; sending = true; int v = lit; Task.Run(delegate { Lamp.Set(spot, v); Dispatcher.BeginInvoke((Action)delegate { sending = false; sent = v; send(); }); }); }; // a screen takes a moment, so only the last of many turns of the wheel is sent
                Action<int> dim1 = delegate(int v) { if (lit < 0) return; lit = Math.Max(0, Math.Min(100, v)); see(); send(); };
                Action read = delegate { if (preview || sending || (DateTime.Now - asked).TotalSeconds < 10) return; asked = DateTime.Now; Task.Run(delegate { int v = Lamp.Read(spot); Dispatcher.BeginInvoke((Action)delegate { if (sending || gone) return; known1 = true; lit = sent = v; see(); }); }); };
                w.View = Tile(line1, "Screen brightness (scroll to change, click to choose)", delegate { if (lit < 0) Apps.Launch("ms-settings:display", "Display settings"); else OpenMenu(w.View, new[] { 100, 75, 50, 25, 0 }.Select(v => Entry(v + "%", delegate { dim1(v); })).ToList()); });
                w.View.MouseWheel += delegate(object o, MouseWheelEventArgs e) { dim1(lit + (e.Delta > 0 ? 5 : -5)); }; w.View.MouseEnter += delegate { read(); }; see();
                w.Update = delegate { if (!known1) read(); }; // later only when the mouse comes to it: asking a screen all the time would be a waste
                return true;
            case "shot": w.View = Tile(icon("\uE722"), "Take a screenshot", delegate { Native.Keys(0x5B, 0x10, 0x53); }); return true;
            case "desktop": w.View = Tile(icon("\uE7F4"), "Show the desktop", delegate { Native.Keys(0x5B, 0x44); }); return true;
        }
        return false;
    }
}

public class NotePanel : GlassPanel
{
    public NotePanel(Dock d, Settings s) : base(d, s, "Electron note", 340, 360)
    {
        Row(Body, Dock.Text("Note", 17, true, "TextBrush"), 0, Auto);
        UIElement view; var t = Input("Write anything, it saves by itself", 14, out view); t.Text = S.Note; t.MaxLength = 20000;
        t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Stretch; ((TextBlock)((Grid)view).Children[0]).VerticalAlignment = VerticalAlignment.Top;
        var save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; Action done = delegate { save.Stop(); D.Save(); };
        save.Tick += delegate { done(); }; t.TextChanged += delegate { S.Note = t.Text; save.Stop(); save.Start(); };
        Closed += delegate { if (save.IsEnabled) done(); D.WidgetsChanged(); };
        var c = Card(view, 12); c.Margin = new Thickness(0, 10, 0, 0); Row(Body, c, 1, Star);
        ContentRendered += delegate { t.Focus(); t.CaretIndex = t.Text.Length; };
    }
}
