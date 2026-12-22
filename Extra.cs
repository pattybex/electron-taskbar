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
                    a.Text = Math.Round(Cpu * 100) + "%"; double hh = line.Height;
                    var p = history.Select((v, i) => new Point(i * line.Width / (history.Length - 1), hh - 2 - v * (hh - 4))).ToArray();
                    Func<bool, Geometry> shape = delegate(bool fill)
                    {
                        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], fill, false); c.PolyLineTo(p, !fill, true); if (fill) { c.LineTo(new Point(line.Width, hh), false, false); c.LineTo(new Point(0, hh), false, false); } }
                        return Goo.Ice(g);
                    };
                    var ink = Goo.Ice(new Pen((Brush)Application.Current.Resources["AccentBrush"], 1.6) { LineJoin = PenLineJoin.Round }); var soft = (Brush)Application.Current.Resources["AccentSoft"];
                    line.Paint(delegate(DrawingContext dc) { dc.DrawGeometry(soft, null, shape(true)); dc.DrawGeometry(null, ink, shape(false)); });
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
