using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

// A wallpaper in the settings window, drawn by the same code as on the desktop: a still picture, or in motion while Live.
public class WallView : Image
{
    static readonly List<WallView> all = new List<WallView>(); static readonly List<Painter.Canvas> waste = new List<Painter.Canvas>(); static readonly AutoResetEvent news = new AutoResetEvent(false); static Thread easel; static bool broken;
    readonly int w, h; readonly WriteableBitmap bmp; readonly byte[] px; volatile Wall.Look look; volatile bool live, dirty, busy, inside, down; volatile float mx, my; double last; Wall.Scene scene; Painter.Canvas canvas; // the last two belong to the easel
    public WallView(double wide, double high, double dpi)
    {
        Width = wide; Height = high; Stretch = Stretch.Fill; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); w = (int)Math.Ceiling(wide * dpi); h = (int)Math.Ceiling(high * dpi); px = new byte[w * h * 4]; Source = bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); Clip = Goo.Ice(new RectangleGeometry(new Rect(0, 0, wide, high), 9, 9));
        Loaded += delegate { lock (all) { if (!all.Contains(this)) all.Add(this); } Ask(); }; Unloaded += delegate { lock (all) { all.Remove(this); if (canvas != null) waste.Add(canvas); canvas = null; scene = null; } news.Set(); }; IsVisibleChanged += delegate { Ask(); };
        MouseMove += delegate(object o, MouseEventArgs e) { var p = e.GetPosition(this); mx = (float)((p.X * 2 - wide) / high); my = (float)((high - p.Y * 2) / high); inside = true; }; MouseLeave += delegate { inside = down = false; }; MouseLeftButtonDown += delegate { down = true; }; MouseLeftButtonUp += delegate { down = false; };
    }
    public void Show(Wall.Look l) { look = l; dirty = true; Ask(); }
    public bool Live { get { return live; } set { live = value; Ask(); } }
    void Ask()
    {
        if (look == null || !IsVisible || broken) return;
        lock (all) if (easel == null && all.Contains(this)) { easel = new Thread(Work) { IsBackground = true, Name = "Wallpaper previews" }; easel.Start(); } news.Set();
    }
    static void Work()
    {
        Wall.Shelf g = null; var clock = Stopwatch.StartNew(); double round = 0;
        try
        {
            while (true)
            {
                WallView[] l; bool wait;
                lock (all)
                {
                    foreach (var c in waste) c.Dispose(); waste.Clear(); wait = all.Any(v => v.live && v.inUse || v.busy); l = all.Where(v => !v.busy && v.look != null && (v.dirty || v.live && v.inUse)).ToArray();
                    if (all.Count == 0) { easel = null; break; }
                }
                if (l.Length == 0) { news.WaitOne(wait ? 5 : 20000); continue; }
                if (g == null) g = new Wall.Shelf();
                foreach (var v in l)
                {
                    double t = clock.Elapsed.TotalSeconds; var look = v.look; bool move = v.live; v.dirty = false; if (v.scene == null || !move) { v.scene = new Wall.Scene(); v.last = t - .016; }
                    lock (all) { if (!all.Contains(v)) continue; if (v.canvas == null) v.canvas = g.G.Paper(v.w, v.h); }
                    v.scene.Step(move ? Math.Min(.05, t - v.last) : 0, look, false, move && v.inside, v.mx, v.my, true, v.down); v.last = t; v.scene.Draw(g, v.canvas, v.w, v.h, 0, 0, 1); g.G.Read(v.canvas, v.px, true); v.busy = true; var me = v;
                    v.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate { me.bmp.WritePixels(new Int32Rect(0, 0, me.w, me.h), me.px, me.w * 4, 0); me.busy = false; news.Set(); });
                }
                do { if (Native.DwmFlush() != 0) Thread.Sleep(8); } while (clock.Elapsed.TotalSeconds - round < .0145); round = clock.Elapsed.TotalSeconds; // about 60 a second, in step with the screen
            }
        }
        catch (Exception e) { App.Log(e); lock (all) { easel = null; broken = true; foreach (var v in all) v.canvas = null; } } // without a graphics card that can do this the pictures stay dark
        if (g != null) g.Dispose();
    }
    volatile bool inUse = true; protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == IsVisibleProperty) inUse = (bool)e.NewValue; }
}

// A small panel to mix a colour: how light and how strong in the square, which one on the strip below.
public class Hues : Popup
{
    const double Wide = 232, High = 148; double hue, full, light; readonly Rectangle ground = new Rectangle { RadiusX = 9, RadiusY = 9 }; readonly Ellipse spot = Knob(), mark = Knob(); readonly TextBox hex = new TextBox { Width = 96, HorizontalAlignment = HorizontalAlignment.Left }; readonly Action<string> to; bool typing;
    static Ellipse Knob() { return new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 3, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Effect = Goo.Ice(new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 5, ShadowDepth = 0, Opacity = .6 }) }; }
    public Hues(UIElement at, string now, Action<string> changed)
    {
        to = changed; PlacementTarget = at; Placement = PlacementMode.Bottom; VerticalOffset = 8; StaysOpen = false; AllowsTransparency = true; PopupAnimation = SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None; From((Color)ColorConverter.ConvertFromString(now));
        var square = new Grid { Width = Wide, Height = High, Background = Brushes.Transparent, Cursor = Cursors.Cross }; square.Children.Add(ground);
        square.Children.Add(new Rectangle { RadiusX = 9, RadiusY = 9, Fill = Goo.Ice(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0)) }); square.Children.Add(new Rectangle { RadiusX = 9, RadiusY = 9, Fill = Goo.Ice(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)) }); square.Children.Add(spot);
        var strip = new Grid { Width = Wide, Height = 16, Margin = new Thickness(0, 12, 0, 12), Background = Brushes.Transparent, Cursor = Cursors.SizeWE }; strip.Children.Add(new Border { Height = 12, CornerRadius = new CornerRadius(6), Background = Goo.Ice(new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(Of(i / 6.0, 1, 1), i / 6.0))), 0)) }); strip.Children.Add(mark);
        Drag(square, p => { full = Goo.Clamp(p.X / Wide); light = 1 - Goo.Clamp(p.Y / High); }); Drag(strip, p => hue = Math.Min(.9999, Goo.Clamp(p.X / Wide)));
        AutomationProperties.SetName(hex, "Colour as a code, such as #3B4FD8"); hex.TextChanged += delegate { if (typing) return; string s = hex.Text.Trim(); if (!s.StartsWith("#")) s = "#" + s; if (Wall.Rgb(s + "," + s + "," + s) == null) return; From((Color)ColorConverter.ConvertFromString(s)); Say(false); }; hex.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; IsOpen = false; } };
        var sp = new StackPanel(); sp.Children.Add(square); sp.Children.Add(strip); sp.Children.Add(hex); Child = new Border { Child = sp, Background = Dock.B("#F51E1E23"), BorderBrush = Dock.B("#26FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14) }; System.Windows.Documents.TextElement.SetForeground(Child, Brushes.White); Say(true, false);
        Opened += delegate { hex.Focus(); hex.SelectAll(); };
    }
    void Drag(Grid g, Action<Point> move) { g.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { g.CaptureMouse(); move(e.GetPosition(g)); Say(true); e.Handled = true; }; g.MouseMove += delegate(object o, MouseEventArgs e) { if (g.IsMouseCaptured) { move(e.GetPosition(g)); Say(true); } }; g.MouseLeftButtonUp += delegate { g.ReleaseMouseCapture(); }; }
    void Say(bool text, bool tell = true)
    {
        var c = Of(hue, full, light); ground.Fill = Goo.Ice(new SolidColorBrush(Of(hue, 1, 1))); spot.Margin = new Thickness(full * Wide - 8, (1 - light) * High - 8, 0, 0); spot.Fill = Goo.Ice(new SolidColorBrush(c)); mark.Margin = new Thickness(hue * Wide - 8, 0, 0, 0); mark.Fill = ground.Fill;
        string s = Picker.Hex(c); if (text) { typing = true; hex.Text = s; typing = false; } if (tell) to(s);
    }
    void From(Color c) { double max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0, d = max - min, r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0; light = max; full = max == 0 ? 0 : d / max; if (d > 0) hue = ((max == r ? (g - b) / d + 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4) / 6) % 1; }
    public static Color Of(double h, double s, double v) { Func<double, byte> f = n => { double k = (n + h * 6) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)))); }; return Color.FromRgb(f(5), f(3), f(1)); }
}

public partial class Dock
{
    static LinearGradientBrush Blend(string three) { return Goo.Ice(new LinearGradientBrush(new GradientStopCollection(three.Split(',').Select((c, i) => new GradientStop(B(c).Color, .12 + i * .38))), 55)); }
    // The wallpaper page. Returns what to do when it comes up.
    Action Wallpapers(Window w)
    {
        Func<string, FrameworkElement> at = n => (FrameworkElement)w.FindName(n); var list = (ListBox)at("WallList"); var dots = (ListBox)at("WallPalettes"); var cards = new Dictionary<string, WallView>(); double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; WallView big = null; bool busy = false; string worn = "";
        var tones = new[] { "WallDeep", "WallMain", "WallLight" }.Select(n => (Button)at(n)).ToArray(); var pick = (Button)at("WallPhotoPick"); var off = (Button)at("WallPhotoOff"); var says = (TextBlock)at("WallPhotoText"); string about = says.Text;
        Func<string> chosen = () => list.SelectedItem == null ? null : (string)((ListBoxItem)list.SelectedItem).Tag; // SelectedValue still tells the one before while the choice changes
        Func<Wall.Kind, WallLook> of = k => { WallLook l; return S.WallLooks.TryGetValue(k.Name, out l) ? l : new WallLook(); };
        Action show = delegate // everything that depends on the choice
        {
            if (big == null) return; var k = Wall.Of(S.WallStyle); var p = S.Paper; big.Show(new Wall.Look(k, p)); cards[k.Name].Show(new Wall.Look(k, p)); ((TextBlock)at("WallName")).Text = k.Name; string three = p.Colours == "" ? k.Own : p.Colours; bool sky = k.Scene == "Hills" && p.Day;
            busy = true; dots.SelectedItem = dots.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == p.Colours && !sky); if (chosen() != k.Name) list.SelectedValue = k.Name; busy = false; for (int i = 0; i < 3; i++) ((Ellipse)tones[i].Content).Fill = B(three.Split(',')[i]);
            at("WallDayRow").Visibility = k.Scene == "Hills" ? Visibility.Visible : Visibility.Collapsed; at("WallPhotoRow").Visibility = k.Photo ? Visibility.Visible : Visibility.Collapsed; at("WallBlurRow").Visibility = k.Scene == "Picture" ? Visibility.Visible : Visibility.Collapsed;
            bool has = p.Photo != "" && File.Exists(System.IO.Path.Combine(Settings.Dir, p.Photo)); pick.Content = has ? "Change photo" : "Choose a photo"; off.Visibility = has ? Visibility.Visible : Visibility.Collapsed; at("WallMixRow").Opacity = dots.Opacity = k.Scene == "Picture" && has ? .4 : 1;
        };
        Action apply = delegate { show(); Wall.Wear(S); save2(); }; // at once, the disk a little later
        Action<Action> change = how => { how(); if (!S.Live) S.Live = true; S.Notify(); apply(); };
        list.SelectionChanged += delegate { if (busy || chosen() == null) return; change(() => S.WallStyle = chosen()); };
        dots.SelectionChanged += delegate { if (busy || dots.SelectedItem == null) return; change(() => { S.Paper.Colours = (string)((ListBoxItem)dots.SelectedItem).Tag; S.Paper.Day = false; }); };
        for (int n = 0; n < 3; n++)
        {
            int i = n; tones[i].Click += delegate
            {
                var k = Wall.Of(S.WallStyle); var three = (S.Paper.Colours == "" ? k.Own : S.Paper.Colours).Split(',');
                new Hues(tones[i], three[i], c => { three[i] = c; change(() => { S.Paper.Colours = string.Join(",", three); S.Paper.Day = false; }); }).IsOpen = true;
            };
        }
        at("WallKnobs").AddHandler(RangeBase.ValueChangedEvent, (RoutedPropertyChangedEventHandler<double>)delegate { if (big != null && !busy) apply(); });
        at("WallKnobs").AddHandler(ToggleButton.ClickEvent, (RoutedEventHandler)delegate { if (big != null) apply(); });
        ((Button)at("WallReset")).Click += delegate { S.WallLooks.Remove(S.WallStyle); S.Notify(); apply(); Unused(); };
        pick.Click += async delegate
        {
            var f = new Microsoft.Win32.OpenFileDialog { Title = "Choose a photo for your wallpaper", Filter = "Photos|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" }; if (f.ShowDialog(w) != true) return; var p = S.Paper; pick.IsEnabled = false; says.Text = "Getting your photo ready...";
            try { string name = await System.Threading.Tasks.Task.Run(() => Photo.Keep(f.FileName, "wall-")); change(() => p.Photo = name); Unused(); says.Text = about; } catch (Exception e) { App.Log(e); says.Text = "Electron can't open that picture. Try a JPG or PNG."; } pick.IsEnabled = true;
        };
        off.Click += delegate { S.Paper.Photo = ""; says.Text = about; apply(); Unused(); };
        System.ComponentModel.PropertyChangedEventHandler told = delegate { string now = S.WallStyle + S.Live; if (now == worn) return; worn = now; show(); }; S.PropertyChanged += told; w.Closed += delegate { S.PropertyChanged -= told; };
        return delegate
        {
            if (big != null) return; big = new WallView(660, 371, dpi) { Live = SystemParameters.ClientAreaAnimation }; big.Clip = Goo.Ice(new RectangleGeometry(new Rect(0, 0, 660, 371), 14, 14)); ((Border)at("WallBig")).Child = big;
            foreach (var k0 in Wall.Kinds)
            {
                var k = k0; var v = new WallView(142, 80, dpi * 2); // twice as fine, so that small shapes keep clean edges
                cards[k.Name] = v; v.Show(new Wall.Look(k, of(k))); var sp = new StackPanel(); sp.Children.Add(v); sp.Children.Add(new TextBlock { Text = k.Name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 2), FontSize = 13 });
                var it = new ListBoxItem { Tag = k.Name, Content = sp }; AutomationProperties.SetName(it, k.Name); it.MouseEnter += delegate { v.Live = SystemParameters.ClientAreaAnimation; }; it.MouseLeave += delegate { v.Live = false; }; list.Items.Add(it);
            }
            foreach (var q in new[] { "Own colours|" }.Concat(Wall.Palettes)) { var p = q.Split('|'); var it = new ListBoxItem { Tag = p[1], ToolTip = p[0], Content = new Ellipse { Width = 22, Height = 22, Fill = p[1] == "" ? (Brush)Goo.Ice(new LinearGradientBrush(new GradientStopCollection(new[] { "#FF5C8A", "#FFC93C", "#38F0A8", "#5AC8FF", "#8A5CFF" }.Select((c, i) => new GradientStop(B(c).Color, i / 4.0))), 45)) : Blend(p[1]) } }; AutomationProperties.SetName(it, p[0]); dots.Items.Add(it); }
            foreach (var b in tones) b.Content = new Ellipse { Width = 26, Height = 26, Stroke = B("#40FFFFFF"), StrokeThickness = 1 };
            show();
        };
    }
    void save2() { tune.Stop(); tune.Start(); }
    void Unused() { var kept = S.WallLooks.Values.Select(l => l.Photo).ToList(); foreach (var f in Directory.GetFiles(Settings.Dir, "wall-*.jpg")) if (!kept.Contains(System.IO.Path.GetFileName(f))) try { File.Delete(f); } catch (IOException) { } } // photos no wallpaper shows any more
}
