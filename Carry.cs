using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

// A widget in the hand: follows the mouse anywhere on the screen, until it is dropped into the bar or let go outside it.
public class Carry : Window
{
    const double Pad = 34; // room around it to grow and tilt
    Dock D; readonly FrameworkElement owner; readonly string id; readonly Border chip; readonly double w, h; double dpi = 1, age; bool done; IntPtr hwnd;
    readonly Spring x = new Spring(0), y = new Spring(0), size = new Spring(.7) { To = 1.06 }, tilt = new Spring(0);
    readonly ScaleTransform st = new ScaleTransform(.7, .7); readonly RotateTransform rt = new RotateTransform();

    public static void Start(Dock d, FrameworkElement owner, string id) // owner: has the mouse button down, and gets the mouse until it is let go
    {
        var v = d.Make(id, true).View; v.IsHitTestVisible = false;
        v.Measure(new Size(600, 200)); if (v.DesiredSize.Width < 1) return;
        new Carry(d, owner, id, v).Go();
    }
    Carry(Dock d, FrameworkElement o, string what, FrameworkElement v)
    {
        D = d; owner = o; id = what; w = v.DesiredSize.Width + 8; h = v.DesiredSize.Height + 8;
        Title = "Electron widget"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false; IsHitTestVisible = false;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12; Width = w + 2 * Pad; Height = h + 2 * Pad;
        chip = new Border { Child = v, Width = w, Height = h, Padding = new Thickness(4), CornerRadius = new CornerRadius(14), Background = Dock.B(D.Light ? "#F2FFFFFF" : "#F2202026"), BorderBrush = Dock.B("#59FFFFFF"), BorderThickness = new Thickness(1), CacheMode = new BitmapCache(), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new TransformGroup { Children = { st, rt } } };
        Content = new Grid { Children = { chip } };
    }
    Point Mouse { get { Native.POINT p; Native.GetCursorPos(out p); return new Point(p.X, p.Y); } }
    void Go()
    {
        hwnd = new WindowInteropHelper(this).EnsureHandle(); var t = HwndSource.FromHwnd(hwnd).CompositionTarget;
        t.BackgroundColor = Colors.Transparent; dpi = t.TransformToDevice.M11; Native.SeeThrough(hwnd, true);
        var p = Mouse; x.X = x.To = p.X; y.X = y.To = p.Y; Put(); Show();
        owner.CaptureMouse(); owner.Cursor = Cursors.SizeAll;
        owner.MouseMove += Moved; owner.PreviewMouseLeftButtonUp += Up; owner.LostMouseCapture += Lost;
        Loop.Run(Step); Moved(null, null);
    }
    void Moved(object o, MouseEventArgs e) { var p = Mouse; x.To = p.X; y.To = p.Y; var at = Dock.At(p.X, p.Y); if (at != D) { D.CarryAway(); D = at; } D.CarryOver(id, w, p); Loop.Run(Step); } // the loop stops when the mouse has rested a while
    void Up(object o, MouseButtonEventArgs e) { e.Handled = true; End(true); }
    void Lost(object o, MouseEventArgs e) { if (e.OriginalSource == owner) End(false); } // taken away by something else: leave the bar as it was
    void End(bool drop)
    {
        if (done) return;
        done = true; owner.MouseMove -= Moved; owner.PreviewMouseLeftButtonUp -= Up; owner.LostMouseCapture -= Lost;
        owner.ReleaseMouseCapture(); owner.Cursor = null;
        if (D.CarryEnd(id, new Point(x.X - (w / 2 - 4) * dpi, y.X - (h / 2 - 4) * dpi), drop)) Close(); // from here on it is the bar's own widget that moves
        else { size.To = .2; age = 0; Loop.Run(Step); }
    }
    void Put() { Native.SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x.X - Width / 2 * dpi), (int)Math.Round(y.X - Height / 2 * dpi), 0, 0, 0x15); }
    bool Step(double dt)
    {
        if (!IsVisible) return false;
        bool busy = false; tilt.To = done ? 0 : Math.Max(-9, Math.Min(9, x.V * .006));
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = x.Step(dt / n, 1500, 74) | y.Step(dt / n, 1500, 74) | size.Step(dt / n, 420, 30) | tilt.Step(dt / n, 260, 26);
        st.ScaleX = st.ScaleY = Math.Max(.1, size.X); rt.Angle = tilt.X; Put();
        if (done) { age += dt / .14; chip.Opacity = 1 - Goo.Clamp(age); if (age >= 1) { Close(); return false; } return true; }
        return busy;
    }
}

public partial class Dock
{
    // ---------- everything on the bar glides to its new place instead of jumping there ----------
    class Move { public readonly Spring X = new Spring(0), Y = new Spring(0), Size = new Spring(1); public readonly ScaleTransform S = new ScaleTransform(); public readonly TranslateTransform T = new TranslateTransform(); public bool Falls; }
    readonly Dictionary<FrameworkElement, Move> moves = new Dictionary<FrameworkElement, Move>();
    IEnumerable<FrameworkElement> OnBar() { return apps.Children.Cast<FrameworkElement>().Concat(widgets.Children.Cast<FrameworkElement>()); }
    Point Rest(FrameworkElement e) { return ((UIElement)e.Parent).TranslatePoint(new Point(0, 0) + VisualTreeHelper.GetOffset(e), this); } // where it belongs, whatever it is doing now
    Move MoveOf(FrameworkElement e)
    {
        Move m; if (moves.TryGetValue(e, out m)) return m;
        m = moves[e] = new Move(); e.RenderTransformOrigin = new Point(.5, .5); e.RenderTransform = new TransformGroup { Children = { m.S, m.T } };
        return m;
    }
    void Glide(Action change)
    {
        if (!IsVisible || Tucked || !SystemParameters.ClientAreaAnimation || apps.Children.Count == 0) { change(); Room(bar.IsMouseOver || slide.X != slide.To); return; }
        var was = OnBar().ToDictionary(e => e, e => Rest(e).X + (moves.ContainsKey(e) ? moves[e].X.X : 0));
        change(); UpdateLayout();
        foreach (var e in OnBar())
        {
            double x;
            if (!was.TryGetValue(e, out x)) MoveOf(e).Size.X = .35;
            else if (Math.Abs(x - Rest(e).X) > .5) MoveOf(e).X.X = x - Rest(e).X;
        }
        foreach (var gone in moves.Keys.Where(k => k.Parent != apps && k.Parent != widgets).ToList()) { gone.RenderTransform = null; moves.Remove(gone); }
        GlideStep(0); Loop.Run(GlideStep);
    }
    bool GlideStep(double dt)
    {
        foreach (var k in moves.ToList())
        {
            var m = k.Value; bool busy = false;
            for (int i = 0, n = Loop.Steps(dt); i < n && dt > 0; i++) busy = m.X.Step(dt / n, 300, 33) | m.Y.Step(dt / n, 340, 27) | m.Size.Step(dt / n, 320, 28);
            m.T.X = m.X.X; m.T.Y = m.Y.X; m.S.ScaleX = m.S.ScaleY = Math.Max(.1, m.Size.X);
            if (m.Falls && Math.Abs(m.Y.X) < 9) { m.Falls = false; if (S.Liquid) liquid.Splash(k.Key.TranslatePoint(new Point(k.Key.ActualWidth / 2, 0), bar).X, -300); }
            if (dt > 0 && !busy) { k.Key.RenderTransform = null; moves.Remove(k.Key); }
        }
        if (moves.Count == 0 && !bar.IsMouseOver && carried == null && slide.X == slide.To) Room(false);
        return moves.Count > 0;
    }

    // ---------- widgets being carried to, along and off the bar ----------
    public bool Editing; public event Action WidgetsEdited; public void CarryAway() { if (carried == null) return; carried = null; slot = null; liquid.Aim(0, 1, 0); Glide(BuildWidgets); } // on to the bar of another screen
    public bool Light { get { return S.Style == "White"; } }
    Border slot; string carried, pressed; Point pressAt;
    void CarrySetup() // while the Widgets page is open, the ones on the bar can be picked up too
    {
        widgets.Background = Brushes.Transparent;
        widgets.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
        {
            pressed = Main.Editing ? S.Widgets.FirstOrDefault(i => made.ContainsKey(i) && made[i].View.IsMouseOver) : null; pressAt = e.GetPosition(this);
        };
        widgets.PreviewMouseMove += delegate(object o, MouseEventArgs e)
        {
            if (pressed == null || carried != null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { pressed = null; return; }
            if ((e.GetPosition(this) - pressAt).Length < 6) return;
            var id = pressed; pressed = null; Carry.Start(this, widgets, id);
        };
    }
    public void CarryOver(string id, double width, Point mouse) // mouse: in screen pixels
    {
        if (carried == null)
        {
            carried = id; Room(true); preview.Leave(); Widget w;
            if (made.TryGetValue(id, out w) && w.View.Parent == widgets) Glide(delegate { widgets.Children.Remove(w.View); });
        }
        var p = PointFromScreen(mouse); var b = bar.TranslatePoint(new Point(0, 0), this);
        bool over = p.X > b.X - 60 && p.X < b.X + bar.ActualWidth + 60 && p.Y > b.Y - 46 && p.Y < b.Y + bar.ActualHeight + 46;
        int now = slot == null ? -1 : widgets.Children.IndexOf(slot);
        int want = !over ? -1 : widgets.Children.Cast<FrameworkElement>().Count(e => e != slot && Rest(e).X + e.ActualWidth / 2 < p.X);
        if (want != now) Glide(delegate
        {
            if (slot != null) widgets.Children.Remove(slot);
            slot = want < 0 ? null : slot ?? new Border { Width = width, Height = 8 };
            if (slot != null) widgets.Children.Insert(want, slot);
        });
        if (S.Liquid) liquid.Aim(p.X - bar.TranslatePoint(new Point(0, 0), this).X, 46, over ? 13 : 0); // the water reaches up for it
    }
    public bool CarryEnd(string id, Point corner, bool drop) // true: it is on the bar now
    {
        int i = slot == null ? -1 : widgets.Children.IndexOf(slot); carried = null; slot = null; liquid.Aim(0, 1, 0);
        var ids = S.Widgets.ToList();
        if (drop) { ids.Remove(id); if (i >= 0) ids.Insert(Math.Min(i, ids.Count), id); }
        SetWidgets(ids);
        if (!drop || i < 0) return false;
        var v = made[id].View; var at = Rest(v); var from = PointFromScreen(corner); var m = MoveOf(v);
        m.X.X = from.X - at.X; m.Y.X = Math.Max(-head, Math.Min(12, from.Y - at.Y)); m.Size.X = 1.06; m.Falls = true;
        GlideStep(0); Loop.Run(GlideStep);
        return true;
    }
    public void SetWidgets(List<string> ids)
    {
        S.Widgets = ids; Save();
        foreach (var d in All.ToList()) { d.Room(true); d.Glide(d.BuildWidgets); Dispatcher.BeginInvoke((Action)d.Paint, DispatcherPriority.Loaded); }
        if (Main.WidgetsEdited != null) Main.WidgetsEdited();
    }

    // ---------- the preview leaves an icon and comes back to it ----------
    public IntPtr Handle { get { return hwnd; } }
    public IntPtr Above { get { return preview.Handle; } }
    double BarScale { get { return bar.TranslatePoint(new Point(1, 0), fit).X - bar.TranslatePoint(new Point(0, 0), fit).X; } } // less than 1 when many apps made it shrink
    double OnBar(double x) { return (x - CentreOf(bar)) / BarScale + bar.ActualWidth / 2; }
    public double Sunk { get { return Math.Abs(shift.Y) + (1 - squeeze.ScaleY) * bar.ActualHeight * BarScale; } } // how far its free side is from its place, on the way out of the screen
    public double Rise(double x) { return liquid.Rise(OnBar(x)) * BarScale; } // how high the water stands there
    public void Tie(double x, double half, double much, double up) { liquid.Tie(OnBar(x), half, much); if (!S.Liquid) much = 0; liquid.Hold(much == 0 ? 0 : OnBar(x), S.IconSize * .8, much * up); } // also lets go when Liquid is turned off meanwhile
    public Color BarTint { get { return ((SolidColorBrush)liquid.Tint).Color; } }
    public double BarLight { get { return light; } } public bool Metal { get { return liquid.Metal; } }
    public void Cast(Blob g, double x, double y, double foot, double own) // what hangs on the bar has its colour, and its metal runs on into it. x, y: the corner of its picture; foot: where it stands on the bar; own: how much further this has flowed
    {
        if (liquid.Glass == null) return; double edge = (liquid.ActualWidth - liquid.Wide) / 2; Point a = liquid.TranslatePoint(new Point(edge, 0), this), b = liquid.TranslatePoint(new Point(edge + 100, 0), this);
        double k = (b.X - a.X) / 100; if (k <= 0) return; a.Offset(Left - x, Top - y); var m = (Point4D)liquid.Glass.GetValue(Pane.Map);
        g.Cast(liquid.Metal); g.Beside(liquid.Glass); g.Set(Blob.Tint, BarTint); if (liquid.Metal) g.Set(Blob.Flow, liquid.Flowed, a.X, a.Y, own);
        g.Set(Blob.Home, m.X / k, m.Y / k, m.Z - a.X * m.X / k, m.W - a.Y * m.Y / k); g.Set(Blob.Own, liquid.Murk, (foot - x - a.X) / k * m.X + m.Z, liquid.ActualHeight / 2 * m.Y + m.W, 0);
    }
    public Color Shown(double x) // the colour of the glass there
    {
        var c = BarTint; if (liquid.Glass == null || liquid.Metal) return Color.FromRgb(c.R, c.G, c.B);
        var soft = (BitmapSource)((ImageBrush)liquid.Glass.GetValue(Pane.Soft)).ImageSource; var r = liquid.Back; double at = OnBar(x) + (liquid.Own ? -r.X : liquid.TranslatePoint(new Point(0, 0), this).X - r.X); var p = new byte[4];
        soft.CopyPixels(new Int32Rect((int)(Goo.Clamp(at / r.Width) * (soft.PixelWidth - 1)), soft.PixelHeight / 2, 1, 1), p, 4, 0); double grey = .3 * p[2] + .59 * p[1] + .11 * p[0], a = c.A / 255.0; bool white = S.Style == "White";
        Func<byte, byte, byte> mix = (v, t) => { double q = Goo.Clamp((grey + (v - grey) * 1.18) / 255); q = white ? 1 - (1 - q) * light : q * light; return (byte)(255 * Goo.Clamp(q + (t / 255.0 - q) * a + .048)); };
        return Color.FromRgb(mix(p[2], c.R), mix(p[1], c.G), mix(p[0], c.B));
    }
    public void Wet(double x, double speed) { if (S.Liquid) liquid.Splash(OnBar(x), speed); }
    public event Action Moved { add { liquid.Moved += value; } remove { liquid.Moved -= value; } }
    int unseen; public void Unseen(bool on) { unseen += on ? 1 : -1; if (unseen != (on ? 1 : 0)) return; Native.SetWindowDisplayAffinity(hwnd, on ? 0x11u : 0u); Sparks.Unseen(on); } // leaves the bar out of pictures of the screen, for a few milliseconds
    public void BlobOut(AppItem a, bool on)
    {
        if (a.Tile == null || a.Tile.Parent == null || a.Pop == null) return;
        if (S.Liquid) liquid.Splash(a.Tile.TranslatePoint(new Point(a.Tile.ActualWidth / 2, 0), bar).X, on ? 230 : -230);
        if (!S.Magnify) return;
        a.Pop.Held = on ? .8 : 0;
        if (on) a.Pop.Kick(300); else { if (!a.Tile.IsMouseOver) a.Pop.Aim(0, 0, S.Grow()); a.Pop.Kick(-260); }
    }
}

// Settings page: every widget there is. Drag one onto the taskbar, or click it.
public class WidgetPage : Grid
{
    readonly Dock D; readonly Settings S; readonly Brush chipFill;
    readonly StackPanel list = new StackPanel { Margin = new Thickness(24, 0, 24, 16) };
    readonly Dictionary<string, Button> cards = new Dictionary<string, Button>();
    string pressId; Point press;

    public WidgetPage(Dock d, Settings s)
    {
        D = d; S = s; Background = Brushes.Transparent; chipFill = Dock.B(S.Style == "White" ? "#E6FFFFFF" : "#99101014");
        Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        list.Children.Add(new TextBlock { Text = "Widgets", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 14, 0, 0) });
        list.Children.Add(new TextBlock { Text = "Click a widget to add or remove it, or drag it onto your taskbar. Drag the ones on your taskbar to move them or pull them off.", TextWrapping = TextWrapping.Wrap, Foreground = Dock.B("#A9A9B2"), Margin = new Thickness(2, 10, 0, 4) });
        Fill();
        PreviewMouseMove += delegate(object o, MouseEventArgs e)
        {
            if (pressId == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { pressId = null; return; }
            if ((e.GetPosition(this) - press).Length < 6) return;
            var id = pressId; pressId = null; Carry.Start(D, this, id);
        };
        Loaded += delegate { D.Editing = true; D.WidgetsEdited += Mark; };
        Unloaded += delegate { D.Editing = false; D.WidgetsEdited -= Mark; };
    }
    void Fill()
    {
        Section("Time and plans", "clock weather sun event count zone timer stopwatch note todo water".Split(' '));
        Section("Your PC", ("system graph busy gpu net ping disk" + (Dock.HasBattery ? " battery" : "") + " bin").Split(' '));
        Section("Controls", "quick volume mixer output mic bright awake shot pick desktop tray".Split(' '));
        Section("Music", "playing media waves".Split(' '));
        Section("AI", new[] { "ai" });
        var bars = new CheckBox { Content = "Show 5-hour and weekly usage bars on the Claude widget", IsChecked = S.AiBars, Margin = new Thickness(2, 0, 0, 4) };
        bars.Click += delegate { S.AiBars = bars.IsChecked == true; D.WidgetsChanged(); };
        list.Children.Add(bars);
        if (Apps.LastGame != null) Section("Steam", new[] { "game" });
        var wrap = Section("Your apps", new string[0]);
        var rest = new Queue<AppEntry>(Apps.All);
        var add = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) }; // a few at a time, so the page opens at once
        add.Tick += delegate { for (int i = 0; i < 4 && rest.Count > 0; i++) wrap.Children.Add(Card("app:" + rest.Dequeue().Id)); if (rest.Count == 0 || !IsLoaded) { add.Stop(); Mark(); } };
        Loaded += delegate { add.Start(); };
        Mark();
    }
    WrapPanel Section(string title, string[] ids)
    {
        list.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 14, 0, 8) });
        var w = new WrapPanel(); list.Children.Add(w);
        foreach (var id in ids) w.Children.Add(Card(id));
        return w;
    }
    Button Card(string id)
    {
        var v = D.Make(id, true).View; v.IsHitTestVisible = false;
        var sp = new StackPanel();
        sp.Children.Add(new Border { Child = v, Background = chipFill, CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 5, 4, 5) });
        if (!id.StartsWith("app:")) sp.Children.Add(new TextBlock { Text = Dock.WidgetName(id), FontSize = 12, Foreground = Dock.B("#A9A9B2"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        var b = new Button { Content = sp, Style = (Style)Application.Current.Resources["Card"], Margin = new Thickness(0, 0, 10, 10) };
        b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { pressId = id; press = e.GetPosition(this); };
        b.Click += delegate { pressId = null; var ids = S.Widgets.ToList(); if (!ids.Remove(id)) ids.Add(id); D.SetWidgets(ids); };
        cards[id] = b;
        return b;
    }
    void Mark()
    {
        foreach (var c in cards)
        {
            bool on = S.Widgets.Contains(c.Key);
            if (on) c.Value.SetResourceReference(Control.BorderBrushProperty, "AccentBrush"); else c.Value.ClearValue(Control.BorderBrushProperty);
            AutomationProperties.SetName(c.Value, Dock.WidgetName(c.Key) + (on ? ", on the taskbar, press to remove" : ", press to add to the taskbar"));
        }
    }
}
