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

// The surface of a drop of water and what comes off it. The app preview and the menus are made of it; Blob.hlsl draws it.
// The surface swings the way a drop's does: the more crests, the faster, and the sooner it is over. Two waves each, a quarter turn apart, so a push can come from anywhere.
public class Swell
{
    class Bead { public int Kind; public double X, Y, U, V, R, Far; } // a loose droplet. 1: thrown off, Far from the edge in the direction X, Y; 2: left behind, Far says how hard it is pulled along; 3: spray from the bar
    static readonly double[] Beat = { 21, 37, 55, 76 }, Fade = { 10.5, 15, 22, 32 }, Calm = { 3, 8, 15, 24 };
    readonly Spring[] swing = Enumerable.Range(0, 8).Select(i => new Spring(0)).ToArray(); readonly Bead[] beads = Enumerable.Range(0, 8).Select(i => new Bead()).ToArray(); readonly Random any = new Random();
    public bool Dry { get { return beads.All(b => b.Kind == 0); } } // no droplets
    public void Rest() { foreach (var s in swing) { s.X = s.To; s.V = 0; } foreach (var b in beads) b.Kind = 0; }
    public void Push(double speed, double from, double sharp = .8) // a knock from that side sets the surface swinging; sharp: how much of it goes into the small waves
    {
        for (int i = 0; i < 4; i++) { double v = speed * Math.Pow(sharp, i), turn = (i + 2) * (from + (any.NextDouble() - .5) * .5); swing[i].Push(v * Math.Cos(turn)); swing[i + 4].Push(v * Math.Sin(turn)); }
    }
    public void Spray() // droplets fly off
    {
        double turn = any.NextDouble() * .5;
        for (int i = 0; i < 6; i++) { double a = -Math.PI * (.5 + new[] { -.44, -.22, .06, .27, .46, -.62 }[i]) + turn - .25; var b = beads[i]; b.Kind = 1; b.X = Math.Cos(a); b.Y = Math.Sin(a); b.R = 4 + any.NextDouble() * 5; b.Far = -b.R; b.U = 640 + any.NextDouble() * 460; }
    }
    public void Lag(double mid, double low, double w, double h, double r) // its corners cannot keep up
    {
        for (int i = 0; i < 6; i++)
        {
            var b = beads[i]; double a = (i % 2 == 0 ? 1 : -1) * new[] { .9, .93, .55 }[i / 2], up = new[] { -.8, .1, -.88 }[i / 2];
            b.Kind = 2; b.X = mid + a * w / 2; b.Y = low - h / 2 + up * h / 2; b.U = b.V = 0; b.R = r * (1 - i * .077); b.Far = 340 + any.NextDouble() * 420;
        }
    }
    public void Drip(double mid, double low, double w) // its lower edge begins to drip
    {
        for (int i = 3; i < 7; i++) { var b = beads[i]; b.Kind = 3; b.X = mid + new[] { -.62, .55, -.2, .84 }[i - 3] * w / 2; b.Y = low - 4; b.U = any.NextDouble() * 60 - 30; b.V = 40 + any.NextDouble() * 160; b.R = 4 + any.NextDouble() * 5; }
    }
    public void Splash(double x, double sea, double hard) // the bar takes it in: a crown, high in the middle
    {
        for (int i = 0; i < 6; i++) { var b = beads[7 - i]; double a = (i - 2.5) / 2.5; b.Kind = 3; b.X = x + a * 15 * hard; b.Y = sea + 3; b.U = (a * 140 + (any.NextDouble() - .5) * 90) * hard; b.V = (-270 - any.NextDouble() * 190) * (1 - Math.Abs(a) * .3) * hard; b.R = (1.8 + any.NextDouble() * 2.8) * hard; }
    }
    public bool Step(double dt, double loose) // true while it moves
    {
        bool busy = false; for (int j = 0; j < 8; j++) { var q = swing[j]; busy |= q.Step(dt, Beat[j % 4] * Beat[j % 4] * loose, Fade[j % 4] * (loose < .4 ? .75 : 1)); if (Math.Abs(q.X) < .1 && Math.Abs(q.V) < 2) q.X = q.V = 0; } // nobody sees less than that
        return busy;
    }
    // moves the droplets; true while there are any. mx, my, w, h: the drop; sea: the surface they fall into; small: it swallows what comes near; ends: they are gone once they are under
    public bool Drops(double dt, double mx, double my, double w, double h, double sea, double fall, bool small, bool ends)
    {
        bool some = false;
        foreach (var b in beads)
        {
            if (b.Kind == 0) continue;
            if (b.Kind == 1) { b.U -= 5.5 * b.U * dt; b.Far += b.U * dt; if (b.Far > 0) b.R -= (3 + b.Far * .3) * dt; if (b.R < 1) b.Kind = 0; } // gets smaller on its way, until it is gone
            else if (b.Kind == 2)
            {
                b.U += ((mx - b.X) * b.Far - b.U * 25) * dt; b.V += ((my - b.Y) * b.Far - b.V * 25) * dt; b.X += b.U * dt; b.Y += b.V * dt;
                double dx = (mx - b.X) / w * 2, dy = (my - b.Y) / h * 2; if (small && dx * dx + dy * dy < 1.3) b.R -= 130 * dt; if (b.R < 1 || ends && b.Y > sea + b.R) b.Kind = 0; // swallowed
            }
            else { b.V += fall * dt; b.X += b.U * dt; b.Y += b.V * dt; if (b.V > 0 && b.Y > sea + b.R + 2) b.Kind = 0; }
            some |= b.Kind != 0;
        }
        return some;
    }
    public void Show(Blob glass, double mid, double low, double w, double h, double from, double round, double point) // from: where the drawn part begins; point: how much it runs out into a point as it falls
    {
        var s = new double[8]; for (int i = 0; i < 8; i++) { double most = .8 * Math.Min(w, h) / Calm[i % 4]; s[i] = most * Math.Tanh(swing[i].X / most); } // a small drop would get spikes from waves a big one hardly shows
        glass.Set(Blob.Swing, s[0], s[1], s[2], s[3]); glass.Set(Blob.Turn, s[4], s[5], s[6], s[7]);
        for (int i = 0; i < 2; i++)
        {
            double[] bx = new double[4], by = new double[4], br = new double[4];
            for (int j = 0; j < 4; j++)
            {
                if (point > .01 && i == 0 && j < 2) { bx[j] = mid - from; br[j] = point * w * (j == 0 ? .27 : .11); by[j] = low - h + 16 * (1 - point) - point * w * (j == 0 ? .05 : .36); continue; }
                var b = beads[i * 4 + j]; if (b.Kind == 0) { bx[j] = by[j] = -9999; continue; }
                double px = b.X, py = b.Y; if (b.Kind == 1) { double n = 7 - 5 * round, f = Math.Pow(Math.Pow(Math.Abs(b.X), n) + Math.Pow(Math.Abs(b.Y), n), -1 / n); px = mid + b.X * (f * w / 2 + b.Far); py = low - h / 2 + b.Y * (f * h / 2 + b.Far); }
                double out1 = b.Kind == 2 ? Math.Max(Math.Abs(px - mid) / w, Math.Abs(py - low + h / 2) / h) * 2 : 0; // it only takes shape as it comes away
                bx[j] = px - from; by[j] = py; br[j] = b.Kind == 1 ? b.R * Goo.Smooth((b.Far + b.R) / (1.6 * b.R)) : b.Kind == 2 ? b.R * Goo.Smooth((out1 - 1.04) / .45) : b.R;
            }
            glass.Set(i == 0 ? Blob.X1 : Blob.X2, bx[0], bx[1], bx[2], bx[3]); glass.Set(i == 0 ? Blob.Y1 : Blob.Y2, by[0], by[1], by[2], by[3]); glass.Set(i == 0 ? Blob.R1 : Blob.R2, br[0], br[1], br[2], br[3]);
        }
    }
}

// What an open app looks like right now: a drop comes away from the app's icon, carrying it along, and bursts open into one live
// picture per window. It swings and throws off droplets like real water, stays tied to the bar, and on the way back it
// gathers itself and splashes into the icon again (Blob.hlsl). When the bar goes down meanwhile it melts, tears off and falls after it.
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

    const double Tall = 168, Deep = Tall + 67, Pad = 42, Ball = 30, Hidden = .17; // height of a picture, of the open panel, room around it, size of the drop, how far it can go before it shows
    class Live { public IntPtr Id; public Win Of; public TextBlock Name; public FrameworkElement At; public Size Source; public Native.RECT Was, Before; public byte Seen, SeenBefore; }
    class Lift { public readonly Spring K = new Spring(1); public readonly ScaleTransform S = new ScaleTransform(); }
    readonly Dock D; readonly Settings S;
    readonly Canvas all = new Canvas(); readonly Surface water = new Surface();
    readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6), Height = Deep - 12 };
    readonly Image seed = new Image { Width = 24, Height = 24, IsHitTestVisible = false, Opacity = 0 }; readonly ScaleTransform seedSize = new ScaleTransform(); readonly TranslateTransform seedAt = new TranslateTransform(); // the icon the drop carries
    readonly MatrixTransform place = new MatrixTransform();
    readonly List<Live> live = new List<Live>(); readonly List<Lift> lifts = new List<Lift>();
    readonly DispatcherTimer open = new DispatcherTimer(), close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) }; // long enough to cross from the icon to the picture
    // outward: how far it is from the icon (0) to its place (1); wide and high: its size in the same way; left and right: the sides of the open panel; foot: where it stands on the bar; lean: how far its top hangs back; show: how much of the cards is there; puff: how far it is blown up beyond its size
    // fall: how far it has dropped; mound: how high the water stands up where it went under; mouseX, mouseY, near: where the mouse is on it, and how much it notices
    readonly Spring outward = new Spring(0), wide = new Spring(0), high = new Spring(0), left = new Spring(0), right = new Spring(0), foot = new Spring(0), lean = new Spring(0), show = new Spring(1), puff = new Spring(0), fall = new Spring(0), mound = new Spring(0), mouseX = new Spring(0), mouseY = new Spring(0), near = new Spring(0);
    double dpi = 1, reach, goal, stir, wet, flow, gulp = 9; int dir, asked, settle, ahead; // dir: 1 comes up from a bar at the bottom, -1 down from the top; goal: width of the open panel; stir: how lively the water is; gulp: where a swelling runs along the neck, 0 to 1; wet: how much the bar still shows of the splash; ahead: which side goes first
    readonly Swell swell = new Swell();
    double deep, ball = Ball, lift, snap, falls; bool sinking, falling, dived, spray; DateTime since; // deep: from the far side of the window to the middle of the bar; ball: size of the drop; lift: how much it gathers in its middle instead of at the neck; snap: how far the neck has torn; sinking: the bar is on its way out of the screen; falling, falls, since: and so is the drop, for how long; dived: it has gone under; spray: droplets are about to come off
    AppItem app, next; string shown = ""; IntPtr hwnd; bool leaving, home; Rect body, neck, area; Color hue; // home: the drop has touched the bar again
    Blob glass; Backdrop seen; Brush behind, tint;
    static readonly Pen rim = Goo.Ice(new Pen(Goo.Ice(new LinearGradientBrush(Color.FromArgb(0x78, 255, 255, 255), Color.FromArgb(0x24, 255, 255, 255), 90)), 1.2));

    public Preview(Dock d, Settings s)
    {
        D = d; S = s; Title = "Electron preview"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; Content = all;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
        row.RenderTransform = place; all.Children.Add(water); all.Children.Add(row);
        seed.RenderTransform = new TransformGroup { Children = { seedSize, seedAt } }; RenderOptions.SetBitmapScalingMode(seed, BitmapScalingMode.Linear); all.Children.Add(seed);
        d.Moved += delegate { if (Out && !Loop.Runs(Step)) Put(); }; // the neck follows the water
        Closing += delegate(object o, System.ComponentModel.CancelEventArgs e) { e.Cancel = !D.gone; };
        open.Tick += delegate { open.Stop(); Ask(next); };
        close.Tick += delegate { Leave(); }; soon.Tick += delegate { Told(); };
        MouseEnter += delegate(object o, System.Windows.Input.MouseEventArgs e) { open.Stop(); close.Stop(); if (near.X < .02) { var p = e.GetPosition(all); mouseX.X = p.X; mouseY.X = p.Y; } };
        MouseMove += delegate(object o, System.Windows.Input.MouseEventArgs e) { if (leaving || glass == null) return; var p = e.GetPosition(all); mouseX.To = p.X; mouseY.To = p.Y; near.To = 1; Loop.Run(Step); }; // the water swells towards it
        MouseLeave += delegate { near.To = 0; Loop.Run(Step); Away(); };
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
    void Bring(IntPtr h) { Fx.Bring(h, S.SwitchStyle, this, app == null ? null : app.Icon); }
    public IntPtr Handle { get { return hwnd; } }
    public Fx.Seat Take(IntPtr h) // where the window's picture is now, for the animation that carries on from there
    {
        var l = live.FirstOrDefault(q => q.Of != null && q.Of.H == h); if (!Out || leaving || l == null || l.Source.Width <= 0 || Math.Min(wide.X, high.X) < .85) return null;
        var at = Fit(new Size(l.Source.Width / dpi, l.Source.Height / dpi), l.At.TransformToAncestor(all).TransformBounds(new Rect(3, 3, l.At.ActualWidth - 6, l.At.ActualHeight - 6))); var panel = body; at.Offset(Left, Top); panel.Offset(Left, Top);
        return new Fx.Seat { Picture = at, Panel = panel, Glass = Goo.Ice(new SolidColorBrush(D.Shown(foot.X))) };
    }
    public void Leave()
    {
        open.Stop(); close.Stop(); asked++;
        if (!Out || leaving) return;
        leaving = true; home = false; near.To = 0; Through(true); Room(true); swell.Push(-150, Math.PI / 2); gulp = -.3; if (wide.X > .5) swell.Lag((left.X + right.X) / 2 - D.Area.X, Low, right.X - left.X, Deep, 6.5);
        Loop.Run(Step);
    }
    public void Sink() // the bar goes down: after it, instead of back into an icon that is no longer there
    {
        if (!Out || sinking) return;
        Leave(); sinking = true; Cover(); Room(true); if (home) return; // it is in the icon already, and goes down with it
        falling = true; dived = false; falls = 0; since = DateTime.Now; D.BlobOut(app, false); fall.V = -outward.V * reach; outward.To = outward.X; outward.V = 0; // from here on it is loose
        double off = foot.X - (left.To + right.To) / 2; left.To += off; right.To += off; swell.Push(170, 0, .55); if (wide.X > .5) swell.Drip((left.X + right.X) / 2 - D.Area.X, Low, right.X - left.X);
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
        double mid = D.BarTop + D.BarHeight / 2; deep = Deep + Pad + reach; double wide = D.Area.Width, high = deep + (dir > 0 ? D.Area.Bottom - mid : mid - D.Area.Y), y = dir > 0 ? mid - deep : D.Area.Y; // down to the edge of the screen, for when it falls
        if (Width != wide) Width = wide; if (Height != high) Height = high; if (Left != D.Area.X) Left = D.Area.X; if (Top != y) Top = y;
    }

    static string Key(AppItem a) { return string.Join("|", a.Windows.Select(w => w.H + (Native.IsIconic(w.H) ? "-" : "")).OrderBy(h => h)); }
    public void Check() // windows open, close and change their names while we are looking at them
    {
        if (!Out || leaving) return;
        app.Windows.RemoveAll(w => !Native.IsWindowVisible(w.H)); // an app that is not pinned leaves the bar with its last window, and nobody updates its list any more
        if (app.Windows.Count == 0 || app.Tile == null) Leave(); else if (Key(app) != shown) Open(app, D.CentreOf(app.Tile));
        else foreach (var l in live) if (l.Name.Text != l.Of.Title) l.Name.Text = l.Of.Title; // a new title is no reason to build it all again
    }

    // Closing or minimising a window: its card answers at once, and goes as soon as the window has done it.
    readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; IntPtr told; bool small; DateTime patience;
    void Tell(IntPtr h, UIElement card, Action<IntPtr> order) { told = h; small = Native.IsIconic(h); patience = DateTime.Now.AddSeconds(4); card.Opacity = .4; order(h); soon.Start(); }
    void Told()
    {
        bool gone = !Native.IsWindowVisible(told); if (!gone && Native.IsIconic(told) == small && DateTime.Now < patience) return;
        soon.Stop(); foreach (UIElement c in row.Children) c.Opacity = 1; // still there: it may ask something first, such as whether to save
        if (gone) D.Tick(); Check();
    }

    public bool Out; public event Action Changed; // Out: there is a preview to see. Its window stays ready in between, without any place on the screen: showing it anew would hold up the first frames.
    static readonly Int32Rect Nowhere = new Int32Rect(0, 0, 0, 0);
    public void Ready()
    {
        if (hwnd == IntPtr.Zero)
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); var src = HwndSource.FromHwnd(hwnd);
            src.CompositionTarget.BackgroundColor = Colors.Transparent; src.AddHook(Hit);
            Native.SeeThrough(hwnd, false); Through(false); Native.Only(hwnd, Nowhere, Nowhere);
        }
        dpi = HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11; Place();
        if (!IsVisible) Show();
    }
    bool warmed;
    public void Warm() // everything the first opening would otherwise wait for
    {
        if (Out) return; Ready(); if (warmed) return; warmed = true;
        foreach (var t in new[] { typeof(Preview), typeof(Swell), typeof(Blob), typeof(Backdrop) }) foreach (var m in t.GetMethods((System.Reflection.BindingFlags)62)) if (!m.IsAbstract) System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); // 62: every method declared there
        if (Pane.Works && glass == null) water.Dye(glass = new Blob()); if (glass != null) glass.Cast(D.Metal); var first = Photograph();
        row.Children.Add(Card(new AppItem { Name = "" }, new Win { H = D.Handle, Title = "abcdefghijklmnopqrstuvwxyz ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789" }, 300)); row.Opacity = 1; row.CacheMode = Goo.Ice(new BitmapCache(dpi)); UpdateLayout(); // drawn, though nobody sees it: that is what fetches the letters
        var t1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; t1.Tick += delegate { t1.Stop(); if (!Out) { Clear(); row.Opacity = 0; row.CacheMode = null; } }; t1.Start();
    }
    public void Rest() { if (!Out && IsVisible) Hide(); } // while the bar is away
    protected override void OnClosed(EventArgs e) { glass = null; water.Dye(null); base.OnClosed(e); }
    public void Open(AppItem a, double centre)
    {
        bool fresh = !Out, under = fresh || leaving && home && outward.X < Hidden; Ready(); // under: there is nothing to see of it, so it can start from anywhere
        if (app != a || fresh || leaving) { if (app != null && app != a && !fresh) D.BlobOut(app, false); D.BlobOut(a, true); }
        open.Stop(); app = a; shown = Key(a); leaving = sinking = falling = false; Through(false);
        bool shader = Pane.Works && (fresh ? seen != null : glass != null); if (!shader) { glass = null; water.Dye(null); } else if (glass == null) water.Dye(glass = new Blob());
        if (fresh && seen != null) { if (shader) glass.Behind(seen.Sharp, seen.Soft); behind = Goo.Ice(new ImageBrush(seen.Soft) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Width, Height) }); seen = null; } // the cards let go of the big picture themselves
        var c = GlassPanel.Tone(S); if (behind == null) c.A = 235; else c.A = Math.Max((byte)105, c.A); tint = Goo.Ice(new SolidColorBrush(c));
        var icon = a.Icon == null ? null : a.Icon.Source; seed.Source = icon; hue = Fx.Colour(icon as BitmapSource);

        past.AddRange(live.Select(q => q.Id)); live.Clear(); lag = 3; Clear(); // the old pictures stay until the new ones are there
        double most = Math.Max(70, Math.Min(300, (D.Area.Width - 40) / a.Windows.Count - 16));
        foreach (var w in a.Windows) row.Children.Add(Card(a, w, most));
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pw = row.DesiredSize.Width;
        double x = Math.Max(D.Area.X + 10 + pw / 2, Math.Min(D.Area.Right - 10 - pw / 2, centre)), was = (left.X + right.X) / 2; left.To = x - pw / 2; right.To = x + pw / 2; foot.To = centre; goal = pw;
        if (under)
        {
            foreach (var s in new[] { outward, wide, high, left, right, foot, lean, show, puff, fall, mound, near }) { s.V = 0; s.X = s.To; } swell.Rest();
            fall.X = fall.To = mound.X = mound.To = near.X = near.To = lift = snap = 0; ball = Ball; for (int i = 0; i < lifts.Count; i++) lifts[i].K.X = .86; // the cards come up one after another
            spray = false; wide.X = high.X = wide.To = high.To = lean.X = lean.To = 0; show.X = show.To = 1; stir = 1; outward.X = Hidden; outward.V = 4; gulp = 9;
        }
        else { ahead = Math.Sign(x - was); show.X = Math.Min(show.X, .15); show.V = 0; if (Math.Abs(x - was) > 4) swell.Push(150, ahead > 0 ? Math.PI : 0, .4); } // the side in front goes first, the rest is pulled along
        outward.To = show.To = 1;
        double l = Math.Min(Math.Min(left.X, left.To), Math.Min(foot.X, foot.To) - 60), r = Math.Max(Math.Max(right.X, right.To), Math.Max(foot.X, foot.To) + 60); // everything it will pass over; only this is drawn
        area = new Rect(Math.Floor(l - D.Area.X - 60), 0, Math.Ceiling(r - l + 120), Height); Cover();
        if (fresh) { Out = true; Changed(); }
        Put(); Room(true); UpdateLayout();
        Native.SetWindowPos(hwnd, D.Handle == IntPtr.Zero ? (IntPtr)(-1) : D.Handle, 0, 0, 0, 0, 0x13); // right behind the bar
        Put(); foreach (var v in live) Lay(v, 1 | 4 | 8);
        Loop.Run(Step);
    }
    static readonly Brush faint = Goo.Ice(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
    void Cover() // what is drawn: down to the middle of the bar, or to the edge of the screen once the bar goes there
    {
        area.Y = 0; area.Height = Height; area.Intersect(new Rect(0, sinking || dir > 0 ? 0 : Height - deep, Width, sinking ? Height : deep));
        if (glass == null) return;
        water.Paint(dc => dc.DrawRectangle(faint, null, area)); glass.Set(Blob.Size, area.Width, area.Height, dpi, dir); glass.Set(Blob.Map, 1 / Width, 1 / Height, area.X / Width, area.Y / Height);
    }
    void Through(bool on) { Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) & ~0x20 | (on ? 0x20 : 0)); } // on its way out a click is meant for what lies behind it
    // Passing the mouse on (Hit) only works towards our own windows, not to the app behind: the window only exists where there is something to see.
    void Room(bool moving)
    {
        if (moving) { Native.Only(hwnd, (int)(area.X * dpi), (int)(area.Y * dpi), (int)Math.Ceiling(area.Right * dpi), (int)Math.Ceiling(area.Bottom * dpi)); return; }
        Func<Rect, double, Int32Rect> px = (r, more) => new Int32Rect((int)((r.X - more) * dpi), (int)((r.Y - (dir > 0 ? more : 0)) * dpi), (int)((r.Width + 2 * more) * dpi), (int)((r.Height + more) * dpi));
        var tie = neck; tie.Inflate(22, 0); Native.Only(hwnd, px(body, 9), px(tie, 0));
    }
    // The mouse only meets the panel itself; everywhere else this window is not there.
    IntPtr Hit(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == 0x21) { handled = true; return (IntPtr)3; } // a press here leaves the focus where it is, so an open menu stays
        if (m == 0x7C && w.ToInt32() == -20) { Marshal.WriteInt32(l, 4, Marshal.ReadInt32(l, 4) | 0x80000); handled = true; return IntPtr.Zero; } // WPF would take LAYERED off, and without it Through does nothing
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

        var icon = a.Icon == null ? null : a.Icon.Source; IntPtr h = w.H; bool small = Native.IsIconic(h); Button b = null;
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 7), Height = 34 };
        Action<Button> right = delegate(Button x) { DockPanel.SetDock(x, System.Windows.Controls.Dock.Right); head.Children.Add(x); };
        right(Button("\uE8BB", "Close " + w.Title, delegate { Tell(h, b, Native.Shut); }));
        if (wide >= 190) right(small ? Button("\uE923", "Restore " + w.Title, delegate { Bring(h); }) : Button("\uE921", "Minimise " + w.Title, delegate { Tell(h, b, Native.Minimise); }));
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
        b = new Button { Content = sp, Padding = new Thickness(7), Focusable = false, Style = (Style)Application.Current.Resources["Flat"], RenderTransformOrigin = new Point(.5, .5), RenderTransform = up.S };
        AutomationProperties.SetName(b, w.Title);
        b.Click += delegate { Bring(w.H); };
        b.MouseEnter += delegate { up.K.To = 1.035; if (!leaving && high.X > .9) swell.Push(55, Math.Atan2(-.3, b.TranslatePoint(new Point(b.ActualWidth / 2, 0), row).X * 2 / Math.Max(1, row.ActualWidth) - 1), .4); Loop.Run(Step); }; b.MouseLeave += delegate { up.K.To = 1; Loop.Run(Step); };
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
        byte now = (byte)(255 * Goo.Smooth((Math.Min(wide.X, high.X) - .5) / .38) * Goo.Smooth(show.X));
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
    double Grown { get { return Mix(ball, Deep, high.X); } } // how tall it is now
    double Low { get { return deep - reach * outward.X + (1 - outward.X) * ball / 2 - lift * (Deep - Grown) + (sinking && !falling ? D.Sunk : fall.X); } } // its lower edge
    double Sea { get { return Math.Min(Height, deep - D.BarHeight / 2 + S.Gap + D.Sunk); } } // the surface it falls into
    // Heights here count towards the bar, so a bar at the top is the same picture upside down.
    void Put()
    {
        double k = outward.X, open = Goo.Clamp(Math.Min(wide.X, high.X)), span = right.X - left.X, pull = (1 - Goo.Smooth(open * 1.4)) * Math.Min(.5, Math.Abs(outward.V) * .05 + Math.Max(0, fall.V) * .00016); // pull: speed draws the drop out
        double W = Math.Max(8, Mix(ball, span, wide.X) * (1 - pull * .55) + 2 * puff.X), H = Math.Max(8, Grown * (1 + pull) - Math.Min(20, Math.Max(0, span - goal) * .08) * open + 2 * puff.X), round = 1 - Goo.Smooth((open - .12) / .5);
        double stand = foot.X - D.Area.X, mid = Mix(foot.X, (left.X + right.X) / 2, Goo.Smooth(k)) - D.Area.X, low = Low;
        double r = Math.Min(Mix(Mix(60, 16, Goo.Smooth(open * 1.3)), 46, Goo.Clamp(puff.X / 9)), Math.Min(W, H) / 2), half = Mix(Ball * .42, 7, Goo.Smooth(k)) * (1 - .45 * Goo.Clamp(snap)), rise = D.Rise(foot.X), before = D.Rise(foot.X - 16), after = D.Rise(foot.X + 16), edge = deep - D.BarHeight / 2 + S.Gap - rise + D.Sunk - mound.X; // edge: of the water
        double side = Math.Max(0, W / 2 - r - half), leaves = Math.Max(mid - side, Math.Min(mid + side, stand)), firm = Goo.Smooth((k - .12) / .2), swell = gulp > 1.3 ? 0 : 8 * Goo.Smooth(1 - Math.Abs(gulp - .5) / .8);
        body = new Rect(mid - W / 2, dir > 0 ? low - H : Height - low, W, H); neck = new Rect(stand - half, dir > 0 ? low : Height - deep, 2 * half, Math.Max(0, deep - low));
        if (falling) { double hold = 1 - Goo.Clamp(snap); D.Tie(foot.X, hold * (half + 8), hold * firm, hold * (S.IconSize * S.Grow() * 1.2 + 2)); }
        else if (leaving && home) D.Tie(foot.X, 26, Goo.Smooth(wet * 2.5), 4); else D.Tie(foot.X, half + 8 + swell * Goo.Smooth(1 - Math.Abs(gulp - 1) * 2), firm, S.IconSize * S.Grow() * 1.2 + 2);
        if (glass != null)
        {
            glass.Set(Blob.Body, mid - area.X, low - H / 2, W / 2, H / 2); glass.Set(Blob.Neck, leaves - area.X, stand - area.X, edge, half);
            glass.Set(Blob.Lie, (before - after) / 32, (rise - (before + after) / 2) / 256 + mound.X / 1800, gulp, swell); glass.Set(Blob.More, snap, mouseX.X - area.X, dir > 0 ? mouseY.X : Height - mouseY.X, near.X);
            glass.Set(Blob.Form, r, (leaving && home ? 3 : Mix(4.5, 8, stir)) * .69, D.BarLight, 0); glass.Set(Blob.Look, S.Style == "White" ? 1 : 0, stir, round, lean.X);
            glass.Set(Blob.Hue, hue.R / 255.0, hue.G / 255.0, hue.B / 255.0, .8 * (1 - Goo.Smooth(open * 1.7)));
            D.Cast(glass, D.Area.X + area.X, Top + area.Y, foot.X, flow); this.swell.Show(glass, mid, low, W, H, area.X, round, falling && !dived ? Goo.Smooth(fall.V / 1300) * round : 0);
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
        // The cards keep their proportions and stay inside, however the water around them stretches.
        double size = Math.Min(1, Math.Min(W / Math.Max(1, goal), H / Deep)), hang = lean.X * dir * size, cx = body.X + (W - goal * size) / 2, cy = body.Y + (H - Deep * size) / 2;
        place.Matrix = new Matrix(size, 0, hang, size, cx - hang * Deep / 2, cy); row.Opacity = Goo.Smooth((open - .35) / .45) * Goo.Smooth(show.X);
        // The icon rides in the middle of the drop, and from there to its place in the first title.
        double go = Goo.Smooth((open - .08) / .6), big = Mix(Ball * .62 / 24, size, go); seedSize.ScaleX = seedSize.ScaleY = big;
        seedAt.X = Mix(body.X + W / 2, cx + 27 * size, go) - 12 * big; seedAt.Y = Mix(body.Y + H / 2, cy + 30 * size, go) - 12 * big; seed.Opacity = 1 - Goo.Smooth((open - .6) / .3);
    }
    void Burst() // it bursts open and throws off droplets
    {
        swell.Push(330, 0); puff.Push(260); gulp = 1.3; spray = true;
    }
    void Splash() { swell.Splash(foot.X - D.Area.X, Sea, falling ? 1.35 : 1); wet = 1; if (falling) mound.Push(330); } // the bar takes it in
    bool Step(double dt)
    {
        if (!Out) return false;
        bool busy = false, still = S.PanelFx == "Off" || !SystemParameters.ClientAreaAnimation;
        if (falling) { wide.To = high.To = 0; if (still) { Gone(); return false; } }
        else if (leaving) { wide.To = high.To = 0; outward.To = still || Math.Max(wide.X, high.X) < .4 ? 0 : .9; } // gathers itself first, then flows home
        else { outward.To = 1; if (wide.To == 0 && (still || outward.X > .5)) { wide.To = high.To = 1; if (!still) Burst(); } } // comes away as a drop, then bursts open
        if (spray && (wide.X > .14 || leaving)) if (leaving) spray = false; else { spray = false; swell.Spray(); } // from a drop that has some size, or it would look like a hand
        double fast = (left.V + right.V) / 2; lean.To = Math.Max(-.09, Math.Min(.09, fast * .00006));
        if (still) { foreach (var s in new[] { outward, wide, high, left, right, foot, lean, show, puff, fall, mound, near }.Concat(lifts.Select(l => l.K))) { s.X = s.To; s.V = 0; } swell.Rest(); stir = lift = snap = 0; gulp = 9; }
        else
        {
            for (int i = 0, n = Loop.Steps(dt); i < n; i++)
            {
                double h = dt / n, loose = Mix(1, .5, Goo.Clamp(wide.X)); // a big drop swings slower than a small one
                busy = outward.Step(h, leaving ? 640 : 700, leaving ? 45 : 39) | high.Step(h, leaving ? 820 : 500, leaving ? 54 : 31) | wide.Step(h, leaving ? 900 : 400, leaving ? 57 : 25)
                    | left.Step(h, ahead < 0 ? 520 : 300, ahead < 0 ? 42 : 31) | right.Step(h, ahead > 0 ? 520 : 300, ahead > 0 ? 42 : 31) | foot.Step(h, 460, 42) | lean.Step(h, 260, 15) | show.Step(h, 800, 56) | puff.Step(h, 190, 17) | mound.Step(h, 260, 15) | mouseX.Step(h, 420, 38) | mouseY.Step(h, 420, 38) | near.Step(h, 120, 21);
                if (falling) { falls += h; fall.V += 5600 * Goo.Smooth((falls - .03) / .1) * h; fall.X += fall.V * h; busy = true; } else busy |= fall.Step(h, 420, 40);
                for (int j = 0; j < lifts.Count; j++) if (high.X > .3 + Math.Min(.6, j * .14) || leaving) busy |= lifts[j].K.Step(h, 380, 26);
                busy |= swell.Step(h, loose) | swell.Drops(h, Mix(foot.X, (left.X + right.X) / 2, Goo.Smooth(outward.X)) - D.Area.X, Low - Grown / 2, Mix(ball, right.X - left.X, wide.X), Grown, Sea, falling ? 3600 : 2300, wide.X < .3, home || falling);
            }
            double lively = leaving || Math.Min(wide.X, high.X) < .85 ? 1 : Goo.Clamp(Math.Abs(fast) / 900); stir += (lively - stir) * (1 - Math.Exp(-dt * (lively > stir ? 30 : 6.5))); if (lively == 0 && stir < .008) stir = 0; else busy = true;
            flow = (flow + dt * (2.4 * stir + Math.Min(1.2, (Math.Abs(mouseX.V) + Math.Abs(mouseY.V)) / 500))) % Pane.Lap; wet = Math.Max(0, wet - dt / .3); double quick = 1 - Math.Exp(-dt * 20); lift += ((falling ? .4 : 0) - lift) * quick; ball += ((falling ? 58 : Ball) - ball) * quick; snap = falling ? 9 * Goo.Smooth((falls - .05) / .17) : Math.Max(0, snap - dt * 60); if (!falling) if (lift < .002) { lift = 0; ball = Ball; } else busy = true;
            if (gulp < 2) { gulp += (leaving ? 1 : -1) * dt / .13; if (gulp < -.3 || gulp > 1.3) gulp = leaving && !home ? -.3 : 9; busy = true; }
        }
        foreach (var l in lifts) l.S.ScaleX = l.S.ScaleY = l.K.X;
        if (falling && !dived && Low > Sea + 6) { dived = true; Splash(); }
        if (falling && (Low - Grown * 1.5 > Height && Math.Abs(mound.X) < .6 && swell.Dry || (DateTime.Now - since).TotalSeconds > 1.6)) { Gone(); return false; } // the time: should hardly any frames be drawn
        if (leaving && !falling && !home && outward.X < .4) { home = true; D.BlobOut(app, false); if (!still) Splash(); } // the icon takes it in
        if (leaving && !falling && outward.X < Hidden && Math.Max(wide.X, high.X) < .12 && swell.Dry) { Gone(); return false; }
        bool moves = leaving || wide.X != 1 || high.X != 1 || left.X != left.To || right.X != right.To || lean.X != 0; // the words are one picture while it moves, and sharp text again after
        if (moves != (row.CacheMode != null)) row.CacheMode = moves ? Goo.Ice(new BitmapCache(dpi)) : null;
        Put(); foreach (var l in live) Lay(l, 1 | 4); if (past.Count > 0 && --lag == 0) Forget();
        settle = busy || leaving ? 0 : settle + 1; if (settle < 4) return true; // the pictures still have to catch up
        Room(false); return false;
    }
    void Gone() { D.Tie(foot.X, 0, 0, 0); Native.Only(hwnd, Nowhere, Nowhere); Clear(); Forget(); picture = null; Out = falling = sinking = false; Changed(); if (!D.IsVisible) Rest(); }
}
