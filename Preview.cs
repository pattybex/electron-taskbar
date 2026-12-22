using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// What an open app looks like right now: a drop leaves the bar at the app's icon and opens into one live picture per
// window; on the way back it is pulled into the icon again. Windows draws the pictures itself, on the graphics card.
// The window sits just behind the bar, so the drop really comes out from under it.
public class Preview : Window
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct THUMB { public uint flags; public Native.RECT dest, source; public byte opacity; public int visible, clientOnly; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr id);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMB p);

    const double Tall = 136, Pad = 14;
    class Live { public IntPtr Id; public FrameworkElement At; public Size Source; public Native.RECT Was, Before; public byte Seen, SeenBefore; }
    class Lift { public readonly Spring K = new Spring(1); public readonly ScaleTransform S = new ScaleTransform(); }
    readonly Dock D; readonly Settings S;
    readonly Canvas all = new Canvas(); readonly Surface water = new Surface();
    readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
    readonly ScaleTransform grow = new ScaleTransform();
    readonly List<Live> live = new List<Live>(); readonly List<Lift> lifts = new List<Lift>();
    readonly DispatcherTimer open = new DispatcherTimer(), close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) }; // long enough to cross from the icon to the picture
    // out: how far it is from the icon (0) to its place (1); wide and high: its size in the same way; x: middle of the window; span: width of the open panel
    readonly Spring outward = new Spring(0), wide = new Spring(0), high = new Spring(0), x = new Spring(0), span = new Spring(0);
    double dpi = 1, icon, panelH, reach, top; int dir, asked, settle; // dir: 1 comes up from a bar at the bottom, -1 down from the top
    AppItem app, next; string shown = ""; IntPtr hwnd; bool leaving; Rect body;
    ImageBrush behind; readonly TranslateTransform still = new TranslateTransform(); Brush tint;
    static readonly Pen rim = Goo.Ice(new Pen(Goo.Ice(new LinearGradientBrush(Color.FromArgb(0x78, 255, 255, 255), Color.FromArgb(0x24, 255, 255, 255), 90)), 1.2));

    public Preview(Dock d, Settings s)
    {
        D = d; S = s; Title = "Electron preview"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; Content = all;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
        row.RenderTransform = grow; all.Children.Add(water); all.Children.Add(row);
        open.Tick += delegate { open.Stop(); Ask(next); };
        close.Tick += delegate { Leave(); };
        MouseEnter += delegate { open.Stop(); close.Stop(); };
        MouseLeave += delegate { Away(); };
    }

    public void Point(AppItem a) // the mouse came onto an icon
    {
        open.Stop(); asked++;
        if (a.Windows.Count == 0) return;
        close.Stop(); next = a;
        bool up = IsVisible && !leaving;
        if (up && a == app) return;
        open.Interval = TimeSpan.FromMilliseconds(up ? 70 : 260); open.Start();
    }
    public void Away() { open.Stop(); asked++; close.Stop(); if (IsVisible) close.Start(); }
    public void Leave()
    {
        open.Stop(); close.Stop(); asked++;
        if (!IsVisible || leaving) return;
        leaving = true; Loop.Run(Step);
    }
    public async void Ask(AppItem a) // opens it; first a blurred picture of what will be behind it
    {
        int me = ++asked;
        if (!IsVisible)
        {
            double k = PresentationSource.FromVisual(D).CompositionTarget.TransformToDevice.M11; var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            double h = Tall + 130, y = S.Position == "Top" ? D.BarTop + D.BarHeight : D.BarTop - h; BitmapSource b = null;
            try { b = await Task.Run(() => Glass.Soft(scr.X, scr.Y + (int)(y * k), scr.Width, (int)(h * k))); } catch (Exception e) { App.Log(e); } // without it the plain tint is used
            if (me != asked) return; // the mouse has already gone
            Behind(b, new Rect(0, y, scr.Width / k, h));
        }
        if (a.Windows.Count > 0 && a.Tile != null && a.Tile.IsVisible) Open(a, D.CentreOf(a.Tile));
    }
    Rect glass;
    void Behind(BitmapSource b, Rect where) { glass = where; behind = b == null ? null : new ImageBrush(b) { ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.FlipXY, Transform = still }; }

    static string Key(AppItem a) { return string.Join("|", a.Windows.Select(w => w.H + w.Title)); }
    public void Check() // windows open, close and change their names while we are looking at them
    {
        if (!IsVisible || leaving) return;
        if (app.Windows.Count == 0 || app.Tile == null) Leave(); else if (Key(app) != shown) Open(app, D.CentreOf(app.Tile));
    }

    public void Open(AppItem a, double centre)
    {
        bool fresh = !IsVisible;
        if (app != a || fresh || leaving) { if (app != null && app != a && !fresh) D.BlobOut(app, false); D.BlobOut(a, true); }
        open.Stop(); app = a; shown = Key(a); leaving = false; dir = S.Position == "Top" ? -1 : 1;
        if (hwnd == IntPtr.Zero)
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); var src = HwndSource.FromHwnd(hwnd);
            src.CompositionTarget.BackgroundColor = Colors.Transparent; src.AddHook(Hit);
            Native.SeeThrough(hwnd, false);
        }
        dpi = HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
        var c = GlassPanel.Tone(S); if (behind == null) c.A = 235; else c.A = Math.Max((byte)105, c.A); tint = Goo.Ice(new SolidColorBrush(c));

        Clear();
        double sw = SystemParameters.PrimaryScreenWidth, most = Math.Max(70, Math.Min(244, (sw - 40) / a.Windows.Count - 16));
        foreach (var w in a.Windows) row.Children.Add(Card(a, w, most));
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pw = row.DesiredSize.Width; panelH = row.DesiredSize.Height;
        double room = S.IconSize * S.Grow() * 1.4 + 8 - S.Gap; // clear of the icon and the water when they swell
        reach = room + D.BarHeight / 2; // from the panel to the middle of the icon
        double mid = Math.Max(10 + pw / 2, Math.Min(sw - 10 - pw / 2, centre));
        icon = centre; x.To = mid; span.To = pw;
        if (fresh) { x.X = mid; span.X = pw; x.V = span.V = outward.X = outward.V = wide.X = wide.V = high.X = high.V = 0; Width = 10; }
        outward.To = wide.To = high.To = 1;
        Width = Math.Max(Width, pw + 2 * Pad); // never narrower while it is on screen: it would flicker
        Height = panelH + Pad + reach; top = dir > 0 ? D.BarTop - room - panelH - Pad : D.BarTop + D.BarHeight / 2;
        Put();
        Show(); UpdateLayout();
        Native.SetWindowPos(hwnd, D.Handle == IntPtr.Zero ? (IntPtr)(-1) : D.Handle, 0, 0, 0, 0, 0x13); // right behind the bar
        Put(); foreach (var l in live) Lay(l, 1 | 4 | 8);
        Loop.Run(Step);
    }
    // The mouse only meets the panel itself; everywhere else this window is not there.
    IntPtr Hit(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m != 0x84) return IntPtr.Zero;
        int v = l.ToInt32(); Native.RECT r; Native.GetWindowRect(h, out r);
        handled = leaving || !body.Contains(((short)v - r.L) / dpi, ((short)(v >> 16) - r.T) / dpi);
        return handled ? (IntPtr)(-1) : IntPtr.Zero;
    }

    FrameworkElement Card(AppItem a, Win w, double most)
    {
        var l = new Live(); SIZE s = new SIZE();
        bool ok = DwmRegisterThumbnail(hwnd, w.H, out l.Id) == 0;
        if (ok) { live.Add(l); ok = DwmQueryThumbnailSourceSize(l.Id, out s) == 0 && s.W > 0 && s.H > 60; } // only a title bar: Windows kept no picture of it
        double wide = ok ? Math.Max(Math.Min(150, most), Math.Min(most, Tall * s.W / s.H)) : Math.Min(190, most);
        l.Source = ok ? new Size(s.W, s.H) : new Size();

        var icon = a.Icon == null ? null : a.Icon.Source;
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 6), Height = 24 };
        var x = Button("\uE8BB", "Close " + w.Title, delegate { Native.PostMessage(w.H, 0x10, IntPtr.Zero, IntPtr.Zero); });
        DockPanel.SetDock(x, System.Windows.Controls.Dock.Right); head.Children.Add(x);
        head.Children.Add(new Image { Source = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0) });
        var name = Dock.Text(w.Title, 12, true, "TextBrush"); name.TextTrimming = TextTrimming.CharacterEllipsis; head.Children.Add(name);

        var pic = new Border { Width = wide, Height = Tall, CornerRadius = new CornerRadius(6) }; pic.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        if (!ok) pic.Child = new Image { Source = icon, Width = 48, Height = 48 };
        l.At = pic;
        var sp = new StackPanel { Width = wide }; sp.Children.Add(head); sp.Children.Add(pic);
        var up = new Lift(); lifts.Add(up);
        var b = new Button { Content = sp, Padding = new Thickness(7), Focusable = false, Style = (Style)Application.Current.Resources["Flat"], RenderTransformOrigin = new Point(.5, .5), RenderTransform = up.S };
        AutomationProperties.SetName(b, w.Title);
        b.Click += delegate { Leave(); Dock.Focus(w.H); };
        b.MouseEnter += delegate { up.K.To = 1.035; Loop.Run(Step); }; b.MouseLeave += delegate { up.K.To = 1; Loop.Run(Step); };
        return b;
    }
    static Button Button(string glyph, string name, Action click)
    {
        var g = Dock.Glyph(glyph, 9); g.Margin = new Thickness(0);
        var b = new Button { Content = g, Width = 24, Height = 24, Padding = new Thickness(0), Focusable = false, Style = (Style)Application.Current.Resources["Flat"] };
        AutomationProperties.SetName(b, name);
        b.Click += delegate(object o, RoutedEventArgs e) { e.Handled = true; click(); }; // not also a click on the card
        return b;
    }

    public static Rect Fit(Size s, Rect box) // whole picture, centred, never larger than it is
    {
        double k = Math.Min(1, Math.Min(box.Width / s.Width, box.Height / s.Height)), w = s.Width * k, h = s.Height * k;
        return new Rect(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }
    // Windows moves the pictures at once, our own drawing shows up two frames later: hold them back, or they stick out of the drop.
    void Lay(Live l, uint flags) // flags: 1 place, 4 opacity, 8 visible
    {
        byte now = (byte)(255 * Goo.Smooth((Math.Min(wide.X, high.X) - .66) / .3));
        var p = new THUMB { flags = flags, opacity = Math.Min(now, l.SeenBefore), visible = l.Source.Width > 0 ? 1 : 0 };
        if (l.Source.Width > 0)
        {
            var at = l.At.TransformToAncestor(all).TransformBounds(new Rect(0, 0, l.At.ActualWidth, l.At.ActualHeight)); at.Scale(dpi, dpi);
            var r = Fit(l.Source, at);
            var to = new Native.RECT { L = (int)Math.Round(r.Left), T = (int)Math.Round(r.Top), R = (int)Math.Round(r.Right), B = (int)Math.Round(r.Bottom) };
            p.dest = l.Before.R == 0 ? to : l.Before; l.Before = l.Was.R == 0 ? to : l.Was; l.Was = to;
        }
        l.SeenBefore = l.Seen; l.Seen = now;
        DwmUpdateThumbnailProperties(l.Id, ref p);
    }
    void Clear() { foreach (var l in live) DwmUnregisterThumbnail(l.Id); live.Clear(); lifts.Clear(); row.Children.Clear(); }

    static double Mix(double a, double b, double k) { return a + (b - a) * k; }
    void Put()
    {
        double left = x.X - Width / 2; int px = (int)Math.Round(left * dpi), py = (int)Math.Round(top * dpi); left = px / dpi;
        Native.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0, 0x15);
        still.X = -left; if (behind != null) behind.Viewport = new Rect(glass.X, glass.Y - top, glass.Width, glass.Height);

        // "Down" is towards the bar: s flips everything for a bar at the top.
        double k = outward.X, W = Mix(26, span.X, wide.X), H = Math.Max(8, Mix(26, panelH, high.X)), mid = Mix(icon - left, Width / 2, Goo.Smooth(k));
        double iconY = dir > 0 ? Height : 0, near = iconY - dir * reach * k; W = Math.Max(8, W);
        body = new Rect(mid - W / 2, dir > 0 ? near - H : near, W, H);
        double r = Math.Min(Mix(60, 16, Goo.Clamp(wide.X)), Math.Min(W, H) / 2), pinch = 15 * (1 - k * 1.12); // the neck gets thinner until it lets go
        Geometry shape = new RectangleGeometry(body, r, r);
        if (pinch > .4)
        {
            var neck = new StreamGeometry(); double foot = Math.Min(W * .42, 20 + pinch * 1.5), d = iconY - near, ic = icon - left, end = near - dir * Math.Min(6, H / 3);
            using (var g = neck.Open())
            {
                g.BeginFigure(new Point(ic - 17, iconY), true, true);
                g.BezierTo(new Point(ic - pinch, iconY - d * .4), new Point(mid - pinch, near + d * .3), new Point(mid - foot, end), true, true);
                g.LineTo(new Point(mid + foot, end), true, true);
                g.BezierTo(new Point(mid + pinch, near + d * .3), new Point(ic + pinch, iconY - d * .4), new Point(ic + 17, iconY), true, true);
            }
            shape = Geometry.Combine(shape, neck, GeometryCombineMode.Union, null);
        }
        shape.Freeze();
        water.Paint(delegate(DrawingContext dc) { if (behind != null) dc.DrawGeometry(behind, null, shape); dc.DrawGeometry(tint, rim, shape); });

        double open = Goo.Clamp(Math.Min(wide.X, high.X)); grow.ScaleX = W / Math.Max(1, span.To); grow.ScaleY = H / Math.Max(1, panelH);
        Canvas.SetLeft(row, body.X); Canvas.SetTop(row, body.Y);
        row.Opacity = Goo.Smooth((open - .45) / .45);
    }
    bool Step(double dt)
    {
        if (!IsVisible) return false;
        bool busy = false; outward.To = wide.To = high.To = leaving ? 0 : 1;
        if (S.PanelFx == "Off" || !SystemParameters.ClientAreaAnimation) foreach (var s in new[] { outward, wide, high, x, span }) { s.X = s.To; s.V = 0; }
        else for (int i = 0, n = Loop.Steps(dt); i < n; i++)
        {
            double h = dt / n; // out: up first, then it spreads. Back: narrow first, then down.
            busy = outward.Step(h, leaving ? 620 : 330, leaving ? 46 : 29) | high.Step(h, leaving ? 700 : 290, leaving ? 50 : 27) | wide.Step(h, leaving ? 900 : 230, leaving ? 58 : 25) | x.Step(h, 380, 38) | span.Step(h, 380, 38);
            foreach (var l in lifts) busy |= l.K.Step(h, 380, 26);
        }
        foreach (var l in lifts) l.S.ScaleX = l.S.ScaleY = l.K.X;
        if (leaving && outward.X < .06) { Hide(); Clear(); D.BlobOut(app, false); return false; }
        Put(); UpdateLayout(); foreach (var l in live) Lay(l, 1 | 4);
        settle = busy || leaving ? 0 : settle + 1; return settle < 4; // the pictures still have to catch up
    }
}
