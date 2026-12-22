using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// A play triangle made of two halves that slide apart into the two pause bars.
public class PlayIcon : Surface
{
    readonly Spring p = new Spring(0); Brush ink = Brushes.White;
    public PlayIcon(double size) { Width = Height = size; VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Center; SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); Draw(); }
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == TextBlock.ForegroundProperty && e.NewValue is Brush) { ink = (Brush)e.NewValue; Draw(); } }
    public bool Playing { get { return p.To == 1; } set { double to = value ? 1 : 0; if (p.To == to) return; p.To = to; if (IsVisible) Loop.Run(Step); else { p.X = to; Draw(); } } }
    bool Step(double dt) { bool busy = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = p.Step(dt / n, 340, 20); Draw(); return busy; }
    void Draw()
    {
        double s = double.IsNaN(Width) ? 0 : Width, k = p.X;
        Func<double, double, double> mix = (a, b) => (a + (b - a) * k) * s;
        Func<double[], double[], Geometry> quad = delegate(double[] a, double[] b)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new Point(mix(a[0], b[0]), mix(a[1], b[1])), true, true); for (int i = 2; i < 8; i += 2) c.LineTo(new Point(mix(a[i], b[i]), mix(a[i + 1], b[i + 1])), true, true); }
            return Goo.Ice(g);
        };
        var pen = Goo.Ice(new Pen(ink.IsFrozen ? ink : ink.CloneCurrentValue(), s * .09) { LineJoin = PenLineJoin.Round });
        Paint(delegate(DrawingContext dc)
        {
            dc.DrawGeometry(ink, pen, quad(new[] { .2, .12, .52, .31, .52, .69, .2, .88 }, new[] { .18, .14, .36, .14, .36, .86, .18, .86 }));
            dc.DrawGeometry(ink, pen, quad(new[] { .52, .31, .84, .5, .84, .5, .52, .69 }, new[] { .64, .14, .82, .14, .82, .86, .64, .86 }));
        });
    }
}

// What is playing, how long is left, and the controls.
public class MusicView : DockPanel
{
    readonly Dock D; readonly TextBlock song = Dock.Text("", 14.5, true, "TextBrush"), by = Dock.Text("", 12, false, "SubBrush"), here = Dock.Text("", 11, false, "SubBrush"), left = Dock.Text("", 11, false, "SubBrush");
    readonly Border art = new Border { Width = 92, Height = 92, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0) };
    readonly Slider seek = new Slider { Maximum = 1, Margin = new Thickness(8, 0, 8, 0) }; readonly PlayIcon play = new PlayIcon(15);
    readonly DispatcherTimer jump = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; bool syncing; DateTime hands;
    public MusicView(Dock d)
    {
        D = d; song.TextTrimming = by.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetName(seek, "Position in the song"); here.Width = left.Width = 34; left.TextAlignment = TextAlignment.Right;
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-8, 0, 0, 0) };
        keys.Children.Add(Key("Previous track", Dock.Glyph("\uE892", 14), delegate { Native.Keys(0xB1); })); keys.Children.Add(Key("Play or pause", play, delegate { D.PlayPause(); Update(); })); keys.Children.Add(Key("Next track", Dock.Glyph("\uE893", 14), delegate { Native.Keys(0xB0); }));
        var time = new DockPanel { Margin = new Thickness(0, 6, 0, 0) }; SetDock(left, System.Windows.Controls.Dock.Right); time.Children.Add(left); time.Children.Add(here); time.Children.Add(seek);
        SetDock(time, System.Windows.Controls.Dock.Bottom); Children.Add(time);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; info.Children.Add(song); info.Children.Add(by); info.Children.Add(keys); Children.Add(art); Children.Add(info);
        jump.Tick += delegate { jump.Stop(); var t = D.Now; if (t == null) return; double to = seek.Value * t.Length; t.Position = to; t.At = DateTime.UtcNow; System.Threading.Tasks.Task.Run(delegate { try { WinRt.Seek(to); } catch (Exception e) { App.Log(e); } }); };
        seek.ValueChanged += delegate { if (syncing) return; hands = DateTime.Now.AddSeconds(1.5); if (D.Now != null) here.Text = Track.Clock(seek.Value * D.Now.Length); jump.Stop(); jump.Start(); }; // once the slider rests, not for every step
        Unloaded += delegate { jump.Stop(); };
        Update();
    }
    static Button Key(string name, FrameworkElement icon, Action click)
    {
        icon.Margin = new Thickness(0); var b = new Button { Content = icon, Width = 36, Height = 34, ToolTip = name, Style = (Style)Application.Current.Resources["Flat"] };
        AutomationProperties.SetName(b, name); b.Click += delegate { click(); }; return b;
    }
    public void Update()
    {
        var t = D.Now; bool timed = t != null && t.Length > 1;
        song.Text = t == null || string.IsNullOrEmpty(t.Title) ? "Nothing playing" : t.Title; by.Text = t == null ? "Start some music and it shows up here" : t.Artist; play.Playing = t != null && t.Playing;
        var b = art.Background as ImageBrush;
        if (t != null && t.Art != null) { if (b == null || b.ImageSource != t.Art) art.Background = Goo.Ice(new ImageBrush(t.Art) { Stretch = Stretch.UniformToFill }); } else art.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        seek.IsEnabled = timed && t.CanSeek; seek.Opacity = timed ? 1 : .4;
        left.Text = timed ? "-" + Track.Clock(t.Length - t.Here) : "";
        if (seek.IsMouseCaptureWithin || DateTime.Now < hands) return;
        syncing = true; seek.Value = timed ? t.Here / t.Length : 0; syncing = false; here.Text = timed ? Track.Clock(t.Here) : "";
    }
}

public class Weather
{
    public class Hour { public DateTime Time; public double Temp, Rain; public int Code; public bool Day; }
    public class Daily { public DateTime Date; public double Min, Max, Rain; public int Code; }
    public string City; public double Temp, Feels, Humidity, Wind; public int Code; public bool Day; public string WindUnit; public DateTime Sunrise, Sunset, Tomorrow, At; public TimeSpan Ahead; // Tomorrow: the next sunrise; Ahead: how much later it is there
    public List<Hour> Hours = new List<Hour>(); public List<Daily> Days = new List<Daily>();

    public static Weather Parse(string json, string city)
    {
        var d = (IDictionary)new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        IDictionary c = (IDictionary)d["current"], h = (IDictionary)d["hourly"], y = (IDictionary)d["daily"];
        Func<object, double> num = v => Convert.ToDouble(v, CultureInfo.InvariantCulture);
        Func<IDictionary, string, int, object> cell = (t, n, i) => ((IList)t[n])[i];
        Func<object, DateTime> time = v => DateTime.Parse((string)v, CultureInfo.InvariantCulture);
        var w = new Weather { City = city, Temp = num(c["temperature_2m"]), Feels = num(c["apparent_temperature"]), Humidity = num(c["relative_humidity_2m"]), Wind = num(c["wind_speed_10m"]), Code = (int)num(c["weather_code"]), Day = num(c["is_day"]) > 0, At = DateTime.Now };
        w.WindUnit = (string)((IDictionary)d["current_units"])["wind_speed_10m"]; if (w.WindUnit == "mp/h") w.WindUnit = "mph";
        var now = time(c["time"]);
        for (int i = 0; i < ((IList)h["time"]).Count && w.Hours.Count < 25; i++)
        {
            var t = time(cell(h, "time", i));
            if (t > now.AddHours(-1)) w.Hours.Add(new Hour { Time = t, Temp = num(cell(h, "temperature_2m", i)), Rain = num(cell(h, "precipitation_probability", i)), Code = (int)num(cell(h, "weather_code", i)), Day = num(cell(h, "is_day", i)) > 0 });
        }
        for (int i = 0; i < ((IList)y["time"]).Count; i++)
            w.Days.Add(new Daily { Date = time(cell(y, "time", i)), Max = num(cell(y, "temperature_2m_max", i)), Min = num(cell(y, "temperature_2m_min", i)), Rain = num(cell(y, "precipitation_probability_max", i)), Code = (int)num(cell(y, "weather_code", i)) });
        w.Sunrise = time(cell(y, "sunrise", 0)); w.Sunset = time(cell(y, "sunset", 0)); w.Tomorrow = w.Days.Count > 1 ? time(cell(y, "sunrise", 1)) : w.Sunrise.AddDays(1); w.Ahead = TimeSpan.FromSeconds(num(d["utc_offset_seconds"])) - TimeZoneInfo.Local.GetUtcOffset(DateTime.Now);
        return w;
    }
    public static string Words(int c, bool day)
    {
        return c == 0 ? (day ? "Sunny" : "Clear") : c == 1 ? "Mostly clear" : c == 2 ? "Partly cloudy" : c == 3 ? "Cloudy" : c <= 48 ? "Foggy" : c <= 57 ? "Drizzle" : c <= 67 ? "Rain" : c <= 77 ? "Snow" : c <= 82 ? "Showers" : c <= 86 ? "Snow showers" : "Thunderstorm";
    }

    // ----- drawn icons -----
    static readonly Brush sun = Dock.B("#FFC93C"), moon = Dock.B("#DCE4FF"), cloud = Dock.B("#F2F5FA"), grey = Dock.B("#AEB9C9"), drop = Dock.B("#4FB4FF"), bolt = Dock.B("#FFD23F");
    static readonly Pen ray = Goo.Ice(new Pen(sun, .07) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), rain = Goo.Ice(new Pen(drop, .07) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), mist = Goo.Ice(new Pen(grey, .07) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    public static void Icon(DrawingContext dc, int code, bool day, Rect r)
    {
        dc.PushTransform(new MatrixTransform(r.Width, 0, 0, r.Height, r.X, r.Y)); // drawn on a 1 by 1 square
        bool clear = code <= 1, some = code == 2;
        if (clear || some)
        {
            var c = clear ? new Point(.5, .5) : new Point(.64, .36); double s = clear ? .23 : .17;
            if (day) { dc.DrawEllipse(sun, null, c, s, s); for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; var v = new Vector(Math.Cos(a), Math.Sin(a)); dc.DrawLine(ray, c + v * (s + .1), c + v * (s + .18)); } }
            else dc.DrawGeometry(moon, null, Goo.Ice(new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(c, s + .1, s + .1), new EllipseGeometry(c + new Vector(.15, -.1), s + .05, s + .05))));
        }
        if (!clear)
        {
            double up = code <= 3 ? .06 : -.08; var b = code >= 51 && code < 71 || code >= 80 && code < 85 || code >= 95 ? grey : cloud;
            dc.DrawEllipse(b, null, new Point(.34, .58 + up), .17, .17); dc.DrawEllipse(b, null, new Point(.52, .47 + up), .22, .22); dc.DrawEllipse(b, null, new Point(.72, .6 + up), .15, .15);
            dc.DrawRoundedRectangle(b, null, new Rect(.2, .56 + up, .66, .19), .095, .095);
            if (code >= 45 && code <= 48) { dc.DrawLine(mist, new Point(.24, .8), new Point(.78, .8)); dc.DrawLine(mist, new Point(.34, .93), new Point(.68, .93)); }
            else if (code >= 95) dc.DrawGeometry(bolt, null, Geometry.Parse("M0.55,0.64 L0.4,0.84 L0.51,0.84 L0.45,1 L0.66,0.77 L0.55,0.77 L0.62,0.64 Z"));
            else if (code >= 71 && code <= 77 || code >= 85) for (int i = 0; i < 3; i++) dc.DrawEllipse(cloud, null, new Point(.34 + i * .18, i == 1 ? .94 : .84), .05, .05);
            else if (code >= 51) for (int i = 0; i < 3; i++) dc.DrawLine(rain, new Point(.36 + i * .18, .78), new Point(.31 + i * .18, .93));
        }
        dc.Pop();
    }
    public static Surface IconView(int code, bool day, double size) { var s = new Surface { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center }; s.Paint(dc => Icon(dc, code, day, new Rect(0, 0, size, size))); return s; }
}

public partial class Dock
{
    public class Widget { public FrameworkElement View; public Action Update, Second, Wave; } // Second: for the ones that count, every second. Wave: something can be heard
    readonly List<Widget> live = new List<Widget>(); readonly Dictionary<string, Widget> made = new Dictionary<string, Widget>(); // made: also the ones taken off, to be put back as they were
    readonly Dictionary<string, Button> anchors = new Dictionary<string, Button>(); // which button a panel opens above
    Weather forecast; string weatherNote = ""; Action weatherChanged;
    public Weather Forecast { get { return Main.forecast; } } public string WeatherNote { get { return Main.weatherNote; } } public event Action WeatherChanged { add { Main.weatherChanged += value; } remove { Main.weatherChanged -= value; } }
    Track now; public Track Now { get { return Main.now; } } bool polling; DateTime trust; // trust: leave the icon alone just after a click, the player needs a moment

    public static string WidgetName(string id)
    {
        if (id.StartsWith("app:")) { var a = Apps.Find(id.Substring(4), ""); return a == null ? "App" : a.Name; }
        switch (id)
        {
            case "system": return "CPU and memory"; case "weather": return "Weather"; case "clock": return "Date and clock"; case "event": return "Next event";
            case "quick": return "Wi-Fi and volume"; case "tray": return "App tray"; case "playing": return "Now playing"; case "media": return "Player buttons"; case "game": return "Last played game"; case "ai": return "Claude usage";
            case "zone": return "World clock"; case "timer": return "Timer"; case "stopwatch": return "Stopwatch"; case "note": return "Note"; case "graph": return "CPU graph"; case "net": return "Internet speed"; case "disk": return "Drive space"; case "battery": return "Battery";
            case "volume": return "Volume"; case "mic": return "Microphone"; case "awake": return "Keep awake"; case "bin": return "Recycle Bin"; case "shot": return "Screenshot"; case "desktop": return "Show desktop";
            case "waves": return "Sound waves"; case "mixer": return "Volume mixer"; case "output": return "Sound output"; case "gpu": return "Graphics card"; case "ping": return "Ping"; case "todo": return "To-do list"; case "pick": return "Colour picker";
            case "count": return "Countdown"; case "water": return "Water tracker"; case "sun": return "Sunrise and sunset"; case "busy": return "Busiest app"; case "bright": return "Screen brightness";
        }
        return id;
    }
    void BuildWidgets()
    {
        widgets.Children.Clear(); live.Clear();
        foreach (var id in S.Widgets)
        {
            Widget w; if (!made.TryGetValue(id, out w)) w = made[id] = Make(id, false);
            live.Add(w); widgets.Children.Add(w.View);
        }
        if (S.City != Main.weatherCity) LoadWeather();
        UpdateWidgets(); PollMedia();
    }
    public void WidgetsChanged()
    {
        Save();
        foreach (var d in All.ToList()) { d.made.Clear(); d.BuildWidgets(); Dispatcher.BeginInvoke((Action)d.Paint, System.Windows.Threading.DispatcherPriority.Loaded); } // made new: a setting changed, or the app list has loaded
    }
    Button Open(object content, string id, string name, string panelName, bool preview)
    {
        Button b = null; b = Tile(content, name, delegate { if (!preview) anchors[panelName] = b; Toggle(panelName); }); // two widgets can open the same panel
        if (!preview) anchors[panelName] = b;
        return b;
    }

    // One widget: its view, and what to do every two seconds. Previews in the settings window use the same code.
    public Widget Make(string id, bool preview)
    {
        double h = S.IconSize + 14, f = Math.Max(10, h * .26);
        var w = new Widget { Update = delegate { } };
        if (id.StartsWith("app:")) AppWidget(w, id.Substring(4), preview);
        else if (id == "system")
        {
            var g = new Grid { Margin = new Thickness(12, 0, 12, 0) };
            foreach (var c in new[] { f * 2.9, 54, f * 3 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c) });
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            Border cpu, ram; TextBlock cpuText, ramText;
            Meter(g, 0, "CPU", f, out cpu, out cpuText); Meter(g, 1, "RAM", f, out ram, out ramText);
            w.View = Open(g, id, "CPU and memory", "system", preview);
            w.Update = delegate { Ease(cpu, 54 * Cpu); cpuText.Text = Math.Round(Cpu * 100) + "%"; Ease(ram, 54 * Ram / 100.0); ramText.Text = Ram + "%"; };
        }
        else if (id == "media" || id == "playing")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 0, 3, 0) };
            var icon = new PlayIcon(S.IconSize * .44);
            var holder = new Border { Child = icon, Width = S.IconSize * .9 };
            var play = Tile(holder, "Play or pause", PlayPause);
            play.MinWidth = 0; play.Margin = new Thickness(0);
            if (id == "media") { sp.Children.Add(MediaKey("\uE892", "Previous track", 0xB1)); sp.Children.Add(play); sp.Children.Add(MediaKey("\uE893", "Next track", 0xB0)); w.Update = delegate { icon.Playing = Now != null && Now.Playing; }; }
            else
            {
                var art = new Border { Width = S.IconSize + 4, Height = S.IconSize + 4, CornerRadius = new CornerRadius(8), Margin = new Thickness(4, 0, 10, 0) };
                var note = Glyph("\uE8D6", S.IconSize * .5); note.HorizontalAlignment = HorizontalAlignment.Center;
                var song = Text("", f * 1.15, true, "TextBrush"); var by = Text("", f, false, "SubBrush");
                song.TextTrimming = by.TextTrimming = TextTrimming.CharacterEllipsis; song.MaxWidth = by.MaxWidth = 130;
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = 80 }; tx.Children.Add(song); tx.Children.Add(by);
                var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(art); row.Children.Add(tx);
                var open = Tile(row, "Now playing", delegate { Toggle("quick"); }); open.Margin = new Thickness(0);
                var track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 3, 0, 0) }; track.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
                var done = new Border { CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left }; done.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); track.Child = done; tx.Children.Add(track); tx.Width = 130;
                sp.Children.Add(open); sp.Children.Add(MediaKey("\uE892", "Previous track", 0xB1)); sp.Children.Add(play); sp.Children.Add(MediaKey("\uE893", "Next track", 0xB0));
                w.Update = delegate
                {
                    var t = Now; icon.Playing = t != null && t.Playing;
                    song.Text = t == null || string.IsNullOrEmpty(t.Title) ? "Nothing playing" : t.Title; bool timed = t != null && t.Length > 1; by.Text = t == null ? "Play something" : timed ? Track.Clock(t.Length - t.Here) + " left, " + t.Artist : t.Artist; done.Width = timed ? 130 * t.Here / t.Length : 0;
                    bool pic = t != null && t.Art != null;
                    var b = art.Background as ImageBrush;
                    if (pic && (b == null || b.ImageSource != t.Art)) art.Background = Goo.Ice(new ImageBrush(t.Art) { Stretch = Stretch.UniformToFill });
                    if (!pic) art.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
                    art.Child = pic ? null : note;
                };
            }
            w.View = sp;
        }
        else if (id == "weather")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 12, 0) };
            var ic = new Surface { Width = h * .62, Height = h * .62, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var tx = Text("", h * .36, true, "TextBrush");
            sp.Children.Add(ic); sp.Children.Add(tx);
            w.View = Open(sp, id, "Weather", "weather", preview);
            w.Update = delegate
            {
                var x = Forecast; string text = x == null ? (WeatherNote == "" ? "Set a city" : WeatherNote) : Math.Round(x.Temp) + "\u00B0";
                if (tx.Text == text && ic.Tag == x) return;
                tx.Text = text; tx.FontSize = x == null ? f * 1.15 : h * .36; ic.Tag = x;
                ic.Paint(dc => Weather.Icon(dc, x == null ? 2 : x.Code, x == null || x.Day, new Rect(0, 0, ic.Width, ic.Height)));
            };
        }
        else if (id == "tray") w.View = Open(Glyph(S.Position == "Top" ? "\uE70D" : "\uE70E", h * .3), id, "App tray", "tray", preview);
        else if (id == "quick")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 0) };
            sp.Children.Add(Glyph("\uE701", h * .36)); sp.Children.Add(Glyph("\uE767", h * .36));
            w.View = Open(sp, id, "Quick settings (scroll for volume)", "quick", preview);
            w.View.MouseWheel += delegate(object o, MouseWheelEventArgs e) { Native.Keys((byte)(e.Delta > 0 ? 0xAF : 0xAE)); };
        }
        else if (id == "clock")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 12, 0) };
            var cal = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0) };
            var dow = Text("", f * .8, true, "TextBrush"); dow.Foreground = B("#FF453A"); dow.HorizontalAlignment = HorizontalAlignment.Center;
            var day = Text("", h * .4, true, "TextBrush"); day.HorizontalAlignment = HorizontalAlignment.Center; day.Margin = new Thickness(0, -3, 0, 0);
            cal.Children.Add(dow); cal.Children.Add(day);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var time = Text("", f * 1.25, true, "TextBrush"); var date = Text("", f, false, "SubBrush");
            tx.Children.Add(time); tx.Children.Add(date); sp.Children.Add(cal); sp.Children.Add(tx);
            w.View = Open(sp, id, "Calendar", "calendar", preview);
            w.Update = delegate { var n = DateTime.Now; dow.Text = n.ToString("ddd").ToUpper(); day.Text = n.Day.ToString(); time.Text = n.ToString("t"); date.Text = n.ToString("dddd"); };
        }
        else if (id == "ai")
        {
            var a = Text("", f * 1.15, true, "TextBrush"); var b = Text("Claude today", f, false, "SubBrush"); int beats = 0;
            var g = new Grid { Margin = new Thickness(4, 0, 0, 0) };
            foreach (var c in new[] { f * 3.1, 54, f * 3 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c) });
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            Border five, week; TextBlock fiveText, weekText; Meter(g, 0, "5 hr", f, out five, out fiveText); Meter(g, 1, "Week", f, out week, out weekText);
            var pair = Pair(Glyph("\uE945", h * .38), a, b); pair.Children.Add(g); var words = pair.Children[1];
            w.View = Open(pair, id, "Claude usage", "ai", preview);
            Action<AiUsage.Limit, Border, TextBlock> show = delegate(AiUsage.Limit l, Border fill, TextBlock t)
            {
                Ease(fill, l == null ? 0 : 54 * Goo.Clamp(l.Used / 100)); t.Text = l == null ? "-" : Math.Round(l.Used) + "%";
                if (l != null && l.Used >= 90) fill.Background = B("#FF453A"); else fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            };
            w.Update = delegate
            {
                if (beats++ % 60 == 0 && !preview) AiUsage.Refresh(); // the logs, every minute or two
                a.Text = !AiUsage.Ready ? "..." : AiUsage.Short(AiUsage.Sum(AiUsage.Since(DateTime.Today))) + " tokens";
                if (beats % 4 == 1) AiUsage.ReadLimits();
                var lim = AiUsage.Limits; bool bars = S.AiBars && lim != null;
                if (bars) { show(lim[0], five, fiveText); show(lim[1], week, weekText); }
                if (bars == (g.Visibility == Visibility.Visible) && bars != (words.Visibility == Visibility.Visible)) return;
                g.Visibility = bars ? Visibility.Visible : Visibility.Collapsed; words.Visibility = bars ? Visibility.Collapsed : Visibility.Visible;
                if (!preview) Dispatcher.BeginInvoke((Action)Paint, System.Windows.Threading.DispatcherPriority.Loaded); // the bar has another width now
            };
        }
        else if (id == "event")
        {
            var what = Text("", f * 1.15, true, "TextBrush"); var when = Text("", f, false, "SubBrush"); what.MaxWidth = 130; what.TextTrimming = TextTrimming.CharacterEllipsis;
            w.View = Tile(Pair(Glyph("\uE787", h * .4), what, when), "Next event", delegate { Toggle("calendar"); });
            w.Update = delegate
            {
                string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var next = S.Events.Where(e => string.CompareOrdinal(e.Key, today) >= 0 && e.Value.Count > 0).OrderBy(e => e.Key, StringComparer.Ordinal).FirstOrDefault();
                DateTime d;
                what.Text = next.Key == null ? "No events" : next.Value[0];
                when.Text = next.Key == null || !DateTime.TryParse(next.Key, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? "Add one in the calendar" : d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(1) ? "Tomorrow" : d.ToString("ddd d MMM");
            };
        }
        else if (id == "game" && Apps.LastGame != null)
        {
            var g = Apps.LastGame; var im = Picture(g); var name = Text(g.Name, f * 1.15, true, "TextBrush"); name.MaxWidth = 130; name.TextTrimming = TextTrimming.CharacterEllipsis;
            w.View = Tile(Pair(im, name, Text("Play again", f, false, "SubBrush")), g.Name, delegate { if (S.LaunchFx) Fx.Launch(im, S.LaunchStyle); Apps.Launch(g.Id, g.Name); });
        }
        else if (!Extra(w, id, preview, h, f)) w.View = new Grid { Width = 0 }; // the app or game is no longer installed
        w.Update();
        return w;
    }
    Image Picture(AppEntry a)
    {
        var im = new Image { Width = S.IconSize * .9, Height = S.IconSize * .9, Margin = new Thickness(6, 0, 4, 0) };
        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.Linear); Apps.IconInto(a, im);
        return im;
    }
    static StackPanel Pair(UIElement icon, TextBlock a, TextBlock b)
    {
        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) }; tx.Children.Add(a); tx.Children.Add(b);
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 12, 0) }; sp.Children.Add(icon); sp.Children.Add(tx);
        return sp;
    }
    Button MediaKey(string glyph, string name, byte key)
    {
        var b = Tile(Glyph(glyph, S.IconSize * .5), name, delegate { Native.Keys(key); }); b.MinWidth = 0; b.Margin = new Thickness(0);
        return b;
    }
    // Any app: whether it is open and how much memory it uses; a click opens it or brings it forward.
    void AppWidget(Widget w, string id, bool preview)
    {
        var e = Apps.Find(id, "");
        if (e == null) { w.View = new Grid { Width = 0 }; return; } // uninstalled, or the app list is still loading
        double f = Math.Max(10, (S.IconSize + 14) * .26);
        var im = Picture(e); var name = Text(e.Name, f * 1.15, true, "TextBrush"); name.MaxWidth = 110; name.TextTrimming = TextTrimming.CharacterEllipsis;
        var state = Text(preview ? "Open or closed, memory" : "", f, false, "SubBrush"); state.MaxWidth = 130;
        var item = AppItem.FromPin(id); item.Icon = im;
        Button b = null;
        w.View = b = Tile(Pair(im, name, state), e.Name, delegate { item.Windows = Native.Windows().Where(x => item.Matches(x.Exe, x.Aumid)).ToList(); Activate(item); });
        if (preview) return;
        var host = new Grid(); item.Tile = b; item.Pop = new Pop(im, host, S.IconSize, S.Position == "Top");
        bool busy = false;
        w.Update = delegate
        {
            var win = items.Where(i => i.Windows.Count > 0 && (i.Pin == id || i.Matches(item.Exe, item.Aumid))).SelectMany(i => i.Windows).FirstOrDefault();
            if (win == null) { state.Text = "Closed"; return; }
            if (busy || tick % 8 != 0 && state.Text != "" && state.Text != "Closed") return;
            busy = true; string exe = Path.GetFileNameWithoutExtension(win.Exe);
            Task.Run(delegate
            {
                long mem = 0; foreach (var p in Process.GetProcessesByName(exe)) using (p) try { mem += p.WorkingSet64; } catch (InvalidOperationException) { }
                Dispatcher.BeginInvoke((Action)delegate { busy = false; state.Text = mem == 0 ? "Open" : mem > 1073741824 ? string.Format("Open, {0:0.0} GB", mem / 1073741824.0) : "Open, " + mem / 1048576 + " MB"; });
            });
        };
    }

    public int Ram;
    void UpdateWidgets()
    {
        long i, k, u;
        Native.GetSystemTimes(out i, out k, out u);
        Cpu = k + u > pTotal ? Math.Max(0, 1 - (double)(i - pIdle) / (k + u - pTotal)) : 0;
        pIdle = i; pTotal = k + u;
        var m = new Native.MEMSTATUS(); m.len = System.Runtime.InteropServices.Marshal.SizeOf(m);
        Native.GlobalMemoryStatusEx(ref m); Ram = m.load;
        Array.Copy(history, 1, history, 0, history.Length - 1); history[history.Length - 1] = Cpu;
        foreach (var w in live) w.Update();
    }
    public void Fresh(string id) { foreach (var d in All) { Widget w; if (d.made.TryGetValue(id, out w)) w.Update(); } }
    public void Sound() { if (away == 0) foreach (var w in live) if (w.Wave != null) w.Wave(); }
    public void PlayPause()
    {
        if (Now != null) { Now.Position = Now.Here; Now.At = DateTime.UtcNow; Now.Playing = !Now.Playing; } // answer at once, the player follows
        Main.trust = DateTime.Now.AddSeconds(1.5); Native.Keys(0xB3); foreach (var d in All) foreach (var l in d.live) l.Update();
    }
    public async void PollMedia(bool asked = false) // only while something shows it
    {
        if (main != null) { main.PollMedia(asked); return; }
        if (polling || !asked && !S.Widgets.Contains("media") && !S.Widgets.Contains("playing")) return;
        polling = true;
        try { var t = await Task.Run((Func<Track>)WinRt.Playing); if (DateTime.Now > trust) { now = t; foreach (var d in All) foreach (var w in d.live) w.Update(); } }
        catch (Exception e) { if (!mediaFailed) App.Log(e); mediaFailed = true; } // once, not every second
        polling = false;
    }
    bool mediaFailed;

    // ---------- weather ----------
    string weatherCity = "";
    static IDictionary Json(string s) { return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(s); }
    public async void LoadWeather()
    {
        if (main != null) { main.LoadWeather(); return; }
        string city = weatherCity = S.City, note = ""; Weather got = null;
        if (!string.IsNullOrWhiteSpace(city))
            try
            {
                using (var wc = new WebClient { Encoding = System.Text.Encoding.UTF8 })
                {
                    var hits = Json(await wc.DownloadStringTaskAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city.Trim())))["results"] as IList;
                    if (hits == null) note = "City not found";
                    else
                    {
                        var hit = (IDictionary)hits[0]; var here = RegionInfo.CurrentRegion;
                        string json = await wc.DownloadStringTaskAsync(string.Format(CultureInfo.InvariantCulture, "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&timezone=auto&forecast_days=7" +
                            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,weather_code,precipitation_probability,is_day" +
                            "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset&temperature_unit={2}&wind_speed_unit={3}",
                            hit["latitude"], hit["longitude"], here.IsMetric ? "celsius" : "fahrenheit", !here.IsMetric || here.TwoLetterISORegionName == "GB" ? "mph" : "kmh"));
                        got = Weather.Parse(json, (string)hit["name"]);
                    }
                }
            }
            catch (Exception) { note = "Weather offline"; }
        if (city != S.City) return; // changed while loading
        if (got == null && note == "Weather offline" && Forecast != null && Forecast.At > DateTime.Now.AddHours(-3) && shownCity == city) return; // a short dropout keeps the last forecast
        forecast = got; weatherNote = note; shownCity = city;
        foreach (var x in All.ToList())
        {
            var d = x; double before = d.bar.ActualWidth; foreach (var w in d.live) w.Update();
            var later = Dispatcher.BeginInvoke((Action)delegate { if (d.bar.ActualWidth != before) d.Paint(); }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        if (weatherChanged != null) weatherChanged();
    }
    string shownCity;
}

// The top of the weather panel: a small moving sky that matches the weather and the time of day.
public class Sky : Surface
{
    readonly int code; readonly bool day; readonly double[] seed = new double[160]; double t, wait;
    readonly Brush back; static readonly Brush puff = Dock.B("#30FFFFFF"), dark = Dock.B("#38202838"), star = Dock.B("#E6FFFFFF"), sunny = Goo.Ice(new RadialGradientBrush(Color.FromArgb(255, 255, 226, 130), Color.FromArgb(0, 255, 200, 80)));
    static readonly Pen wet = Goo.Ice(new Pen(Dock.B("#8CCFE8FF"), 1.4));
    public Sky(int c, bool d)
    {
        code = c; day = d; var r = new Random(4); for (int i = 0; i < seed.Length; i++) seed[i] = r.NextDouble();
        bool wetDay = c >= 45;
        back = Goo.Ice(day ? wetDay ? Grad("#5B7185", "#8FA3B3") : c == 3 ? Grad("#5F83A8", "#A9BFD2") : Grad("#2277D9", "#7CC4F8") : wetDay ? Grad("#141C2B", "#33435A") : Grad("#0A1033", "#34407E"));
        Loaded += delegate { Loop.Run(Step); };
    }
    static LinearGradientBrush Grad(string a, string b) { return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), 90); }
    bool Step(double dt) { t += dt; wait += dt; if (wait > .03) { wait = 0; Draw(); } return IsVisible; }
    public void Draw()
    {
        double w = ActualWidth, h = ActualHeight; if (w < 10) return;
        Paint(delegate(DrawingContext dc)
        {
            dc.PushClip(Goo.Ice(new RectangleGeometry(new Rect(0, 0, w, h), 18, 18)));
            dc.DrawRectangle(back, null, new Rect(0, 0, w, h));
            if (code <= 2 && day) { double k = 74 + Math.Sin(t * 1.1) * 5; dc.DrawEllipse(sunny, null, new Point(w - 70, 52), k * 1.5, k * 1.5); dc.DrawEllipse(Dock.B("#FFE08A"), null, new Point(w - 70, 52), 27, 27); }
            if (code <= 2 && !day)
            {
                for (int i = 0; i < 40; i++) { dc.PushOpacity(.35 + .65 * Math.Abs(Math.Sin(t * (.5 + seed[i]) + i))); dc.DrawEllipse(star, null, new Point(seed[i] * w, seed[i + 40] * h * .85), .6 + seed[i + 80], .6 + seed[i + 80]); dc.Pop(); }
                Weather.Icon(dc, 0, false, new Rect(w - 112, 12, 84, 84));
            }
            if (code >= 2) for (int i = 0; i < 7; i++)
            {
                double s = 34 + seed[i] * 40, x = (seed[i + 9] * (w + 300) + t * (7 + seed[i + 20] * 12)) % (w + 300) - 150, y = seed[i + 31] * h * .5 + 6; var b = code >= 51 ? dark : puff;
                dc.DrawEllipse(b, null, new Point(x, y), s * 1.5, s * .62); dc.DrawEllipse(b, null, new Point(x + s * .5, y - s * .3), s * .8, s * .6);
            }
            bool snow = code >= 71 && code <= 77 || code == 85 || code == 86;
            if (snow || code >= 51) for (int i = 0; i < 60; i++)
            {
                double v = snow ? 34 + seed[i] * 40 : 330 + seed[i] * 200, y = (seed[i + 60] * h + t * v) % (h + 24) - 12, x = seed[i + 30] * (w + 40) - 20;
                if (snow) dc.DrawEllipse(star, null, new Point(x + Math.Sin(t + i) * 9, y), 1.4 + seed[i], 1.4 + seed[i]); else dc.DrawLine(wet, new Point(x, y), new Point(x - 3, y + 11));
            }
            if (code >= 95 && t % 4.2 < .16) dc.DrawRectangle(puff, null, new Rect(0, 0, w, h));
            dc.Pop();
        });
    }
}

public class WeatherPanel : GlassPanel
{
    readonly StackPanel page = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
    public WeatherPanel(Dock d, Settings s) : base(d, s, "Electron weather", 430, 690)
    {
        UIElement view;
        var city = Input("Type a city, press Enter", 13, out view); city.Text = S.City; city.MaxLength = 80;
        city.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key != Key.Enter) return; S.City = city.Text.Trim(); S.Notify(); D.Save(); D.LoadWeather(); };
        var row = new DockPanel(); var pin = Dock.Glyph("\uE707", 14); pin.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(pin); row.Children.Add(view);
        var box = Card(row, 0); box.Padding = new Thickness(14, 0, 14, 0); box.Height = 38; box.CornerRadius = new CornerRadius(19);
        Row(Body, box, 0, Auto);
        Row(Body, new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }, 1, Star);
        Action changed = Draw; D.WeatherChanged += changed; Closed += delegate { D.WeatherChanged -= changed; };
        Draw();
        if (D.Forecast == null || D.Forecast.At < DateTime.Now.AddMinutes(-10)) D.LoadWeather();
    }
    static string Deg(double v) { return Math.Round(v) + "\u00B0"; }
    static TextBlock White(string t, double size, bool bold) { var x = Dock.Text(t, size, bold, "TextBrush"); x.Foreground = Brushes.White; return x; }
    static FormattedText Mark(string t, double size, Brush b) { return new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, b, 1); }

    void Draw()
    {
        page.Children.Clear();
        var w = D.Forecast;
        if (w == null || w.Days.Count == 0 || w.Hours.Count < 2) { var t = Dock.Text(S.City == "" ? "Type your city above to see the weather." : D.WeatherNote == "" ? "Loading the weather..." : D.WeatherNote, 14, false, "SubBrush"); t.Margin = new Thickness(6, 10, 0, 0); page.Children.Add(t); return; }
        // now
        var hero = new Grid { Height = 168 }; hero.Children.Add(new Sky(w.Code, w.Day));
        var big = new StackPanel { Margin = new Thickness(18, 10, 18, 12), VerticalAlignment = VerticalAlignment.Center };
        big.Children.Add(White(w.City, 15, true)); var temp = White(Deg(w.Temp), 58, true); temp.Margin = new Thickness(-3, -6, 0, -4); big.Children.Add(temp);
        big.Children.Add(White(Weather.Words(w.Code, w.Day), 15, true)); big.Children.Add(White("Feels like " + Deg(w.Feels) + "    High " + Deg(w.Days[0].Max) + "    Low " + Deg(w.Days[0].Min), 12.5, false));
        hero.Children.Add(big); page.Children.Add(hero);

        // next 24 hours
        var curve = new Surface { Height = 118 }; Brush ink = (Brush)Application.Current.Resources["TextBrush"], sub = (Brush)Application.Current.Resources["SubBrush"];
        curve.SizeChanged += delegate { curve.Paint(dc => Hours(dc, w, curve.ActualWidth, ink, sub)); };
        var hc = Card(curve, 10); hc.Margin = new Thickness(0, 10, 0, 10); page.Children.Add(hc);

        // week
        var week = new StackPanel(); double lo = w.Days.Min(x => x.Min), hi = Math.Max(lo + 1, w.Days.Max(x => x.Max));
        foreach (var x in w.Days)
        {
            var g = new Grid { Height = 27 }; int col = 0;
            Action<FrameworkElement, double> cell = delegate(FrameworkElement e, double width) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? Star : new GridLength(width) }); Grid.SetColumn(e, col++); g.Children.Add(e); };
            cell(Dock.Text(x == w.Days[0] ? "Today" : x.Date.ToString("dddd"), 13, true, "TextBrush"), 92);
            cell(Weather.IconView(x.Code, true, 22), 28);
            var rain = Dock.Text(x.Rain >= 10 ? Math.Round(x.Rain) + "%" : "", 12, false, "TextBrush"); rain.Foreground = Dock.B("#4FB4FF"); rain.Margin = new Thickness(4, 0, 0, 0); cell(rain, 42);
            var min = Dock.Text(Deg(x.Min), 13, false, "SubBrush"); min.TextAlignment = TextAlignment.Right; min.Margin = new Thickness(0, 0, 8, 0); cell(min, 38);
            var range = new Surface { Height = 6, VerticalAlignment = VerticalAlignment.Center }; double a = (x.Min - lo) / (hi - lo), b = (x.Max - lo) / (hi - lo);
            range.SizeChanged += delegate { double rw = range.ActualWidth; range.Paint(delegate(DrawingContext dc) { dc.DrawRoundedRectangle((Brush)Application.Current.Resources["TrackBrush"], null, new Rect(0, 0, rw, 6), 3, 3); dc.DrawRoundedRectangle(warm, null, new Rect(a * rw, 0, Math.Max(6, (b - a) * rw), 6), 3, 3); }); };
            cell(range, 0);
            var max = Dock.Text(Deg(x.Max), 13, true, "TextBrush"); max.Margin = new Thickness(8, 0, 0, 0); cell(max, 36);
            week.Children.Add(g);
        }
        page.Children.Add(Card(week, 12));

        // details
        var four = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-4, 8, -4, 0) };
        foreach (var x in new[] { new[] { "Humidity", w.Humidity + "%" }, new[] { "Wind", Math.Round(w.Wind) + " " + w.WindUnit }, new[] { "Sunrise", w.Sunrise.ToString("t") }, new[] { "Sunset", w.Sunset.ToString("t") } })
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; var n = Dock.Text(x[0], 11.5, false, "SubBrush"); var v = Dock.Text(x[1], 14, true, "TextBrush"); n.HorizontalAlignment = v.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(n); sp.Children.Add(v); var c = Card(sp, 8); c.Margin = new Thickness(4, 0, 4, 0); four.Children.Add(c);
        }
        page.Children.Add(four);
    }
    static readonly Brush warm = Goo.Ice(new LinearGradientBrush(Color.FromRgb(90, 190, 255), Color.FromRgb(255, 186, 60), 0));
    static void Hours(DrawingContext dc, Weather w, double width, Brush ink, Brush sub)
    {
        if (width < 50) return;
        int n = w.Hours.Count; double lo = w.Hours.Min(x => x.Temp), hi = Math.Max(lo + 3, w.Hours.Max(x => x.Temp)), step = width / n;
        var p = w.Hours.Select((x, i) => new Point(step * (i + .5), 68 - (x.Temp - lo) / (hi - lo) * 30)).ToArray();
        for (int i = 0; i < n; i++) { double r = w.Hours[i].Rain / 100 * 26; if (r > 1) dc.DrawRoundedRectangle(rainBar, null, new Rect(p[i].X - step * .32, 100 - r, step * .64, r), 2, 2); }
        var line = new StreamGeometry(); using (var g = line.Open()) { g.BeginFigure(p[0], false, false); Goo.Curve(g, p, false); }
        dc.DrawGeometry(null, new Pen(warm, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        for (int i = 1; i < n - 1; i += 4)
        {
            var x = w.Hours[i]; var t = Mark(Deg(x.Temp), 12, ink); dc.DrawText(t, new Point(p[i].X - t.Width / 2 + 2, p[i].Y - 21));
            Weather.Icon(dc, x.Code, x.Day, new Rect(p[i].X - 10, p[i].Y + 6, 20, 20));
            var c = Mark(x.Time.ToString("t"), 10.5, sub); dc.DrawText(c, new Point(Math.Max(0, p[i].X - c.Width / 2), 103));
        }
    }
    static readonly Brush rainBar = Dock.B("#594FB4FF");
}
