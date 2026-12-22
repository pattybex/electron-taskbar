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

// What an open app looks like right now: a drop comes away from the app's icon, carrying it along, and pops open into one live
// picture per window. It stays tied to the bar; on the way back it gathers itself and flows into the icon again (Blob.hlsl).
// Windows draws the pictures itself, on the graphics card.
// The window sits just behind the bar, so the drop really comes out from under it.
public class Preview : Window
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct THUMB { public uint flags; public Native.RECT dest, source; public byte opacity; public int visible, clientOnly; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMB p);

    const double Tall = 168, Deep = Tall + 67, Pad = 14, Ball = 30, Hidden = .17; // height of a picture, of the open panel, room around it, size of the drop, how far it can go before it shows
    class Live { public IntPtr Id; public Win Of; public TextBlock Name; public FrameworkElement At; public Size Source; public Native.RECT Was, Before; public byte Seen, SeenBefore; }
    class Lift { public readonly Spring K = new Spring(1); public readonly ScaleTransform S = new ScaleTransform(); }
    readonly Dock D; readonly Settings S;
    readonly Canvas all = new Canvas(); readonly Surface water = new Surface();
    readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6), Height = Deep - 12 };
    readonly Image seed = new Image { Width = 24, Height = 24, IsHitTestVisible = false, Opacity = 0 }; readonly ScaleTransform seedSize = new ScaleTransform(); readonly TranslateTransform seedAt = new TranslateTransform(); // the icon the drop carries
    readonly ScaleTransform grow = new ScaleTransform(); readonly TranslateTransform place = new TranslateTransform();
    readonly List<Live> live = new List<Live>(); readonly List<Lift> lifts = new List<Lift>();
    readonly DispatcherTimer open = new DispatcherTimer(), close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) }; // long enough to cross from the icon to the picture
    // out: how far it is from the icon (0) to its place (1); wide and high: its size in the same way; x: its middle; foot: where it stands on the bar; span: width of the open panel; wob: how much it still wobbles
    readonly Spring outward = new Spring(0), wide = new Spring(0), high = new Spring(0), x = new Spring(0), foot = new Spring(0), span = new Spring(0), wob = new Spring(0);
    double dpi = 1, reach, age; int dir, asked, settle; // dir: 1 comes up from a bar at the bottom, -1 down from the top
    AppItem app, next; string shown = ""; IntPtr hwnd; bool leaving, home; Rect body, neck, area; Color hue; // home: the drop has touched the bar again
    Blob glass; Backdrop seen; double light = 1; Brush behind, tint;
    static readonly Pen rim = Goo.Ice(new Pen(Goo.Ice(new LinearGradientBrush(Color.FromArgb(0x78, 255, 255, 255), Color.FromArgb(0x24, 255, 255, 255), 90)), 1.2));

    public Preview(Dock d, Settings s)
    {
        D = d; S = s; Title = "Electron preview"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; Content = all;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
        row.RenderTransform = new TransformGroup { Children = { grow, place } }; all.Children.Add(water); all.Children.Add(row);
        seed.RenderTransform = new TransformGroup { Children = { seedSize, seedAt } }; RenderOptions.SetBitmapScalingMode(seed, BitmapScalingMode.Linear); all.Children.Add(seed);
        d.Moved += delegate { if (Out && !Loop.Runs(Step)) Put(); }; // the neck follows the water
        Closing += delegate(object o, System.ComponentModel.CancelEventArgs e) { e.Cancel = !D.gone; };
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
        bool up = Out && !leaving;
        if (up && a == app) return;
        if (!Out) Behind(); // so nothing has to be waited for when it opens
        open.Interval = TimeSpan.FromMilliseconds(up ? 40 : 100); open.Start();
    }
    public void Away() { open.Stop(); asked++; close.Stop(); if (Out) close.Start(); }
    public void Leave()
    {
        open.Stop(); close.Stop(); asked++;
        if (!Out || leaving) return;
        leaving = true; home = false; Room(true); Loop.Run(Step);
    }
    public async void Ask(AppItem a) // opens it; first a picture of what will be behind it
    {
        int me = ++asked;
        if (!Out)
        {
            var b = await Behind();
            if (me != asked) return; // the mouse has already gone
            if (!Out) seen = b;
        }
        if (a.Windows.Count > 0 && a.Tile != null && a.Tile.IsVisible) Open(a, D.CentreOf(a.Tile));
    }
    Task<Backdrop> picture; DateTime taken;
    Task<Backdrop> Behind() { if (picture == null || (DateTime.Now - taken).TotalSeconds > .7) { taken = DateTime.Now; picture = Photograph(); } return picture; }
    async Task<Backdrop> Photograph()
    {
        double k = PresentationSource.FromVisual(D).CompositionTarget.TransformToDevice.M11; Place();
        int px = (int)Math.Round(Left * k), py = (int)Math.Round(Top * k), w = (int)Math.Round(Width * k), h = (int)Math.Round(Height * k);
        D.Unseen(true);
        try { return await Task.Run(() => Backdrop.Screen(px, py, w, h, 0)); } catch (System.ComponentModel.Win32Exception) { return null; } catch (Exception e) { App.Log(e); return null; } // without it the plain tint is used
        finally { D.Unseen(false); }
    }
    void Place() // as wide as the screen: it never has to move, only what is drawn in it
    {
        dir = S.Position == "Top" ? -1 : 1; reach = S.IconSize * S.Grow() * 1.4 + 16 - S.Gap + D.BarHeight / 2; // from the panel to the middle of the icon: clear of the icon and the water when they swell
        double wide = D.Area.Width, high = Deep + Pad + reach, mid = D.BarTop + D.BarHeight / 2, y = dir > 0 ? mid - high : mid;
        if (Width != wide) Width = wide; if (Height != high) Height = high; if (Left != D.Area.X) Left = D.Area.X; if (Top != y) Top = y;
    }

    static string Key(AppItem a) { return string.Join("|", a.Windows.Select(w => w.H + (Native.IsIconic(w.H) ? "-" : "")).OrderBy(h => h)); }
    public void Check() // windows open, close and change their names while we are looking at them
    {
        if (!Out || leaving) return;
        if (app.Windows.Count == 0 || app.Tile == null) Leave(); else if (Key(app) != shown) Open(app, D.CentreOf(app.Tile));
        else foreach (var l in live) if (l.Name.Text != l.Of.Title) l.Name.Text = l.Of.Title; // a new title is no reason to build it all again
    }

    public bool Out; public event Action Changed; // Out: there is a preview to see. Its window stays ready in between, without any place on the screen: showing it anew would hold up the first frames.
    static readonly Int32Rect Nowhere = new Int32Rect(0, 0, 0, 0);
    public void Ready()
    {
        if (hwnd == IntPtr.Zero)
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); var src = HwndSource.FromHwnd(hwnd);
            src.CompositionTarget.BackgroundColor = Colors.Transparent; src.AddHook(Hit);
            Native.SeeThrough(hwnd, false); Native.Only(hwnd, Nowhere, Nowhere);
        }
        dpi = HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; Place();
        if (!IsVisible) Show();
    }
    bool warmed;
    public void Warm() // everything the first opening would otherwise wait for
    {
        if (Out) return; Ready(); if (warmed) return; warmed = true;
        foreach (var t in new[] { typeof(Preview), typeof(Blob), typeof(Backdrop) }) foreach (var m in t.GetMethods((System.Reflection.BindingFlags)62)) if (!m.IsAbstract) System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); // 62: every method declared there
        if (Pane.Works && glass == null) water.Dye(glass = new Blob()); var first = Photograph();
        row.Children.Add(Card(new AppItem { Name = "" }, new Win { H = D.Handle, Title = "abcdefghijklmnopqrstuvwxyz ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789" }, 300)); row.Opacity = 1; row.CacheMode = Goo.Ice(new BitmapCache(dpi)); UpdateLayout(); // drawn, though nobody sees it: that is what fetches the letters
        var t1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; t1.Tick += delegate { t1.Stop(); if (!Out) { Clear(); row.Opacity = 0; row.CacheMode = null; } }; t1.Start();
    }
    public void Rest() { if (!Out && IsVisible) Hide(); } // while the bar is away
    public void Open(AppItem a, double centre)
    {
        bool fresh = !Out; Ready();
        if (app != a || fresh || leaving) { if (app != null && app != a && !fresh) D.BlobOut(app, false); D.BlobOut(a, true); }
        open.Stop(); app = a; shown = Key(a); leaving = false;
        bool shader = Pane.Works && (fresh ? seen != null : glass != null); if (!shader) { glass = null; water.Dye(null); } else if (glass == null) water.Dye(glass = new Blob());
        if (fresh && seen != null) { light = seen.Dim(S.Style == "White"); if (shader) glass.Behind(seen.Sharp, seen.Soft); behind = Goo.Ice(new ImageBrush(seen.Soft) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Width, Height) }); seen = null; } // the cards let go of the big picture themselves
        var c = GlassPanel.Tone(S); if (behind == null) c.A = 235; else c.A = Math.Max((byte)105, c.A); tint = Goo.Ice(new SolidColorBrush(c));
        var icon = a.Icon == null ? null : a.Icon.Source; seed.Source = icon; hue = Fx.Colour(icon as BitmapSource);

        past.AddRange(live.Select(q => q.Id)); live.Clear(); lag = 3; Clear(); // the old pictures stay until the new ones are there
        double most = Math.Max(70, Math.Min(300, (D.Area.Width - 40) / a.Windows.Count - 16));
        foreach (var w in a.Windows) row.Children.Add(Card(a, w, most));
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pw = row.DesiredSize.Width;
        x.To = Math.Max(D.Area.X + 10 + pw / 2, Math.Min(D.Area.Right - 10 - pw / 2, centre)); foot.To = centre; span.To = pw;
        if (fresh)
        {
            foreach (var s in new[] { outward, wide, high, wob, x, foot, span }) { s.V = 0; s.X = s.To; }
            wide.X = high.X = wide.To = high.To = wob.X = wob.To = 0; age = 0; outward.X = Hidden;
        }
        outward.To = 1;
        double l = Math.Min(Math.Min(x.X - span.X / 2, x.To - pw / 2), Math.Min(foot.X, foot.To) - 40), r = Math.Max(Math.Max(x.X + span.X / 2, x.To + pw / 2), Math.Max(foot.X, foot.To) + 40); // everything it will pass over; only this is drawn
        area = new Rect(Math.Floor(l - D.Area.X - 2 * Pad), 0, Math.Ceiling(r - l + 4 * Pad), Height); area.Intersect(new Rect(0, 0, Width, Height));
        if (glass != null)
        {
            water.Paint(dc => dc.DrawRectangle(faint, null, area)); glass.Set(Blob.Size, area.Width, area.Height, dpi, dir); glass.Set(Blob.Map, 1 / Width, 1 / Height, area.X / Width, 0);
            glass.Set(Blob.Tint, c); glass.Set(Blob.Foot, D.BarTint);
        }
        if (fresh) { Out = true; Changed(); }
        Put(); Room(true); UpdateLayout();
        Native.SetWindowPos(hwnd, D.Handle == IntPtr.Zero ? (IntPtr)(-1) : D.Handle, 0, 0, 0, 0, 0x13); // right behind the bar
        Put(); foreach (var v in live) Lay(v, 1 | 4 | 8);
        Loop.Run(Step);
    }
    static readonly Brush faint = Goo.Ice(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
    // Passing the mouse on (Hit) only works towards our own windows, not to the app behind: the window only exists where there is something to see.
    void Room(bool moving)
    {
        if (moving) { Native.Only(hwnd, (int)(area.X * dpi), 0, (int)Math.Ceiling(area.Right * dpi), (int)Math.Ceiling(area.Bottom * dpi)); return; }
        Func<Rect, double, Int32Rect> px = (r, more) => new Int32Rect((int)((r.X - more) * dpi), (int)((r.Y - (dir > 0 ? more : 0)) * dpi), (int)((r.Width + 2 * more) * dpi), (int)((r.Height + more) * dpi));
        var tie = neck; tie.Inflate(22, 0); Native.Only(hwnd, px(body, 9), px(tie, 0));
    }
    // The mouse only meets the panel itself; everywhere else this window is not there.
    IntPtr Hit(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == 0x21) { handled = true; return (IntPtr)3; } // a press here leaves the focus where it is, so an open menu stays
        if (m != 0x84) return IntPtr.Zero;
        int v = l.ToInt32(); Native.RECT r; Native.GetWindowRect(h, out r);
        var at = new Point(((short)v - r.L) / dpi, ((short)(v >> 16) - r.T) / dpi);
        handled = leaving || !body.Contains(at) && !neck.Contains(at);
        return handled ? (IntPtr)(-1) : IntPtr.Zero;
    }

    FrameworkElement Card(AppItem a, Win w, double most)
    {
        var l = new Live(); SIZE s = new SIZE();
        bool ok = DwmRegisterThumbnail(hwnd, w.H, out l.Id) == 0;
        if (ok) { live.Add(l); ok = DwmQueryThumbnailSourceSize(l.Id, out s) == 0 && s.W > 0 && s.H > 60; } // only a title bar: Windows kept no picture of it
        double wide = ok ? Math.Max(Math.Min(150, most), Math.Min(most, Tall * s.W / s.H)) : Math.Min(190, most);
        l.Source = ok ? new Size(s.W, s.H) : new Size();

        var icon = a.Icon == null ? null : a.Icon.Source; IntPtr h = w.H; bool small = Native.IsIconic(h);
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 7), Height = 34 };
        Action<Button> right = delegate(Button x) { DockPanel.SetDock(x, System.Windows.Controls.Dock.Right); head.Children.Add(x); };
        right(Button("\uE8BB", "Close " + w.Title, delegate { Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }));
        if (wide >= 190) right(small ? Button("\uE923", "Restore " + w.Title, delegate { Leave(); Dock.Focus(h); }) : Button("\uE921", "Minimise " + w.Title, delegate { Native.ShowWindowAsync(h, 6); }));
        head.Children.Add(new Image { Source = icon, Width = 24, Height = 24, Margin = new Thickness(0, 0, 9, 0) });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; head.Children.Add(words);
        TextBlock app = Dock.Text(Dock.NameOf(a) + (small ? ", minimised" : ""), 12.5, true, "TextBrush"), name = Dock.Text(w.Title, 11, false, "SubBrush"); l.Of = w; l.Name = name;
        foreach (var t in new[] { app, name }) { t.TextTrimming = TextTrimming.CharacterEllipsis; words.Children.Add(t); }

        var pic = new Border { Width = wide, Height = Tall, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2) }; pic.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        if (h == D.LastActive && !small) pic.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); // the one in use
        if (!ok) pic.Child = new Image { Source = icon, Width = 56, Height = 56 };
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
        byte now = (byte)(255 * Goo.Smooth((Math.Min(wide.X, high.X) - .4) / .45));
        var p = new THUMB { flags = flags, opacity = Math.Min(now, l.SeenBefore), visible = l.Source.Width > 0 ? 1 : 0 };
        if (l.Source.Width > 0)
        {
            var at = l.At.TransformToAncestor(all).TransformBounds(new Rect(3, 3, l.At.ActualWidth - 6, l.At.ActualHeight - 6)); at.Scale(dpi, dpi);
            var r = Fit(l.Source, at);
            var to = new Native.RECT { L = (int)Math.Round(r.Left), T = (int)Math.Round(r.Top), R = (int)Math.Round(r.Right), B = (int)Math.Round(r.Bottom) };
            p.dest = l.Before.R == 0 ? to : l.Before; l.Before = l.Was.R == 0 ? to : l.Was; l.Was = to;
        }
        l.SeenBefore = l.Seen; l.Seen = now;
        DwmUpdateThumbnailProperties(l.Id, ref p);
    }
    readonly List<IntPtr> past = new List<IntPtr>(); int lag;
    void Forget() { foreach (var p in past) DwmUnregisterThumbnail(p); past.Clear(); }
    void Clear() { foreach (var l in live) DwmUnregisterThumbnail(l.Id); live.Clear(); lifts.Clear(); row.Children.Clear(); }

    static double Mix(double a, double b, double k) { return a + (b - a) * k; }
    void Put()
    {
        // Heights here count towards the bar, so a bar at the top is the same picture upside down.
        double k = outward.X, open = Goo.Clamp(Math.Min(wide.X, high.X)), W = Math.Max(8, Mix(Ball, span.X, wide.X)), H = Math.Max(8, Mix(Ball, Deep, high.X));
        double stand = foot.X - D.Area.X, mid = Mix(foot.X, x.X, Goo.Smooth(k)) - D.Area.X, low = Height - reach * k + (1 - k) * Ball / 2;
        double r = Math.Min(Mix(60, 16, Goo.Smooth(open)), Math.Min(W, H) / 2), half = Mix(Ball * .42, 7, Goo.Smooth(k)), rise = D.Rise(foot.X), before = D.Rise(foot.X - 16), after = D.Rise(foot.X + 16), edge = Height - D.BarHeight / 2 + S.Gap - rise; // edge: of the water
        double side = Math.Max(0, W / 2 - r - half), leaves = Math.Max(mid - side, Math.Min(mid + side, stand)), firm = Goo.Smooth((k - .12) / .2);
        body = new Rect(mid - W / 2, dir > 0 ? low - H : Height - low, W, H); neck = new Rect(stand - half, dir > 0 ? low : 0, 2 * half, Math.Max(0, Height - low));
        D.Tie(foot.X, half + 8, firm, S.IconSize * S.Grow() * 1.2 + 2);
        if (glass != null)
        {
            glass.Set(Blob.Body, mid - area.X, low - H / 2, W / 2, H / 2); glass.Set(Blob.Neck, leaves - area.X, stand - area.X, edge, half);
            glass.Set(Blob.Lie, (before - after) / 32, (rise - (before + after) / 2) / 256, 0, 0);
            glass.Set(Blob.Form, r, 4.5, light, D.BarLight(light)); glass.Set(Blob.Look, S.Style == "White" ? 1 : 0, wob.X * 5, age * 16 % (2 * Math.PI), 0);
            glass.Set(Blob.Hue, hue.R / 255.0, hue.G / 255.0, hue.B / 255.0, .8 * (1 - Goo.Smooth(open * 1.7)));
        }
        else
        {
            var tie = new StreamGeometry(); double end = low - Math.Min(6, H / 3), d = Math.Max(1, edge + 2 - end); // without a graphics card: the same shape in plain glass
            using (var g = tie.Open())
            {
                g.BeginFigure(new Point(stand - half - 12, edge + 2), true, true);
                g.BezierTo(new Point(stand - half, edge - d * .3), new Point(leaves - half, end + d * .4), new Point(leaves - half - 6, end), true, true);
                g.LineTo(new Point(leaves + half + 6, end), true, true);
                g.BezierTo(new Point(leaves + half, end + d * .4), new Point(stand + half, edge - d * .3), new Point(stand + half + 12, edge + 2), true, true);
            }
            var shape = Goo.Ice(Geometry.Combine(new RectangleGeometry(new Rect(mid - W / 2, low - H, W, H), r, r), tie, GeometryCombineMode.Union, dir > 0 ? null : new ScaleTransform(1, -1, 0, Height / 2)));
            water.Paint(delegate(DrawingContext dc) { if (behind != null) dc.DrawGeometry(behind, null, shape); dc.DrawGeometry(tint, rim, shape); });
        }
        grow.ScaleX = W / Math.Max(1, span.To); grow.ScaleY = H / Deep; place.X = body.X; place.Y = body.Y; row.Opacity = Goo.Smooth((open - .3) / .5);
        // The icon rides in the middle of the drop, and from there to its place in the first title.
        double go = Goo.Smooth((open - .08) / .6), big = Mix(Ball * .62 / 24, Math.Min(grow.ScaleX, grow.ScaleY), go); seedSize.ScaleX = seedSize.ScaleY = big;
        seedAt.X = body.X + Mix(W / 2, 27 * grow.ScaleX, go) - 12 * big; seedAt.Y = body.Y + Mix(H / 2, 30 * grow.ScaleY, go) - 12 * big; seed.Opacity = 1 - Goo.Smooth((open - .6) / .3);
    }
    bool Step(double dt)
    {
        if (!Out) return false;
        bool busy = false, still = S.PanelFx == "Off" || !SystemParameters.ClientAreaAnimation; age += dt;
        if (leaving) { wide.To = high.To = 0; outward.To = still || Math.Max(wide.X, high.X) < .4 ? 0 : .9; } // gathers itself first, then flows home
        else { outward.To = 1; if (wide.To == 0 && (still || outward.X > .5)) { wide.To = high.To = 1; wob.V = 16; } } // comes away as a drop, then pops open
        if (still) foreach (var s in new[] { outward, wide, high, x, foot, span, wob }) { s.X = s.To; s.V = 0; }
        else for (int i = 0, n = Loop.Steps(dt); i < n; i++)
        {
            double h = dt / n;
            busy = outward.Step(h, leaving ? 640 : 760, leaving ? 47 : 45) | high.Step(h, leaving ? 820 : 520, leaving ? 54 : 34) | wide.Step(h, leaving ? 900 : 430, leaving ? 57 : 31) | x.Step(h, 380, 38) | foot.Step(h, 460, 42) | span.Step(h, 380, 38) | wob.Step(h, 420, 15);
            foreach (var l in lifts) busy |= l.K.Step(h, 380, 26);
        }
        foreach (var l in lifts) l.S.ScaleX = l.S.ScaleY = l.K.X;
        if (leaving && !home && outward.X < .4) { home = true; D.BlobOut(app, false); } // the icon takes it in
        if (leaving && outward.X < Hidden && Math.Max(wide.X, high.X) < .12) { D.Tie(foot.X, 0, 0, 0); Native.Only(hwnd, Nowhere, Nowhere); Clear(); Forget(); picture = null; Out = false; Changed(); return false; }
        bool moves = leaving || wide.X != 1 || high.X != 1; // the words are one picture while it opens, and sharp text again after
        if (moves != (row.CacheMode != null)) row.CacheMode = moves ? Goo.Ice(new BitmapCache(dpi)) : null;
        Put(); foreach (var l in live) Lay(l, 1 | 4); if (past.Count > 0 && --lag == 0) Forget();
        settle = busy || leaving ? 0 : settle + 1; if (settle < 4) return true; // the pictures still have to catch up
        Room(false); return false;
    }
}
