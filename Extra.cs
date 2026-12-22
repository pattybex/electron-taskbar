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
    static Color? picked;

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
