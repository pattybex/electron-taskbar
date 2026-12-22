using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;

public class Spring
{
    public double X, V, To;
    double aim, was = double.NaN, push; // aim glides to To, so every movement gathers speed instead of starting with a jerk
    public Spring(double x) { X = To = x; }
    public void Push(double speed) { push += speed; } // a shove, handed over within a few frames
    public bool Step(double dt, double stiff, double damp) // true while still moving
    {
        if (X != was) aim = X; // put somewhere else since
        aim += (To - aim) * Math.Min(1, Math.Sqrt(stiff) * 2.9 * dt);
        double p = push * Math.Min(1, dt * 60); push -= p;
        V += ((aim - X) * stiff - V * damp) * dt + p;
        X += V * dt; was = X;
        if (Math.Abs(To - X) < .0008 && Math.Abs(V) < .008 && Math.Abs(push) < .01) { X = was = aim = To; V = push = 0; return false; }
        return true;
    }
}

// Spring physics for one icon: size, lift, lean and a glow in the icon's own colour.
public class Pop
{
    public static string Kind = "Calm"; public static bool Loose { get { return Kind == "Bouncy" || Kind == "Jelly"; } }
    public double Held; // stays at least this lifted, while its preview is out
    readonly Spring shine = new Spring(0), size = new Spring(1), lift = new Spring(0), lean = new Spring(0), skew = new Spring(0), hop = new Spring(0), wob = new Spring(0), turn = new Spring(0); bool turned; // wob: wider and lower, or thinner and taller (Jelly); turn: how often it has been turned over (Flip)
    Surface tube; double lit = -1, was; Color own; // Neon: the light around the icon, and for how long it has been on
    Func<bool> hopping; double beat; // how far into the hop
    readonly ScaleTransform st = new ScaleTransform(1, 1); readonly RotateTransform rt = new RotateTransform();
    readonly SkewTransform kt = new SkewTransform(); readonly TranslateTransform tt = new TranslateTransform();
    readonly FrameworkElement el; readonly Rectangle glow = new Rectangle { IsHitTestVisible = false, Opacity = 0 };
    readonly double up; bool painted;

    // host must be the Grid that holds the icon; the glow goes underneath it.
    public Pop(FrameworkElement icon, Grid host, double iconSize, bool downwards)
    {
        el = icon; up = downwards ? 1 : -1;
        el.RenderTransformOrigin = new Point(.5, downwards ? 0 : 1);
        el.RenderTransform = new TransformGroup { Children = { st, kt, rt, tt } };
        glow.Width = glow.Height = iconSize * 1.9; glow.Margin = new Thickness(-iconSize);
        glow.RenderTransform = tt;
        host.Children.Insert(0, glow);
    }
    // near: 0 far away .. 1 right under the mouse; side: -1 .. 1, where on the icon the mouse is
    public void Aim(double near, double side, double grow)
    {
        near = Math.Max(near, Held); if (Kind == "Jelly") wob.Push((near - was) * 7); if (Kind == "Neon" ? near > .6 && lit < 0 : false) lit = 0; if (Kind == "Flip" && near > .6 && !turned) { turned = true; turn.To++; } else if (near < .3) turned = false; was = near; size.To = 1 + near * grow; lift.To = near * near * grow * 14; shine.To = Kind == "Neon" ? Goo.Smooth(near * 1.6 - .6) : near * near * .75;
        lean.To = grow == 0 ? 0 : side * (Loose ? 8 : 2.5) * near; skew.To = grow == 0 ? 0 : side * (Loose ? -6 : -1.5) * near;
        Wake();
    }
    public void Kick(double force) { if (!Loose) force *= .55; lift.Push(force); size.Push(-force * .012); if (Loose) lean.Push(force * .7); if (Kind == "Jelly") wob.Push(-force * .009); Wake(); }
    public void Hop(Func<bool> on) { hopping = on; hop.To = Loose ? 15 : 9; if (hop.X == 0) beat = 0; Wake(); } // up and down in one even wave for as long as on() says so
    void Wake()
    {
        if (!painted)
        {
            var c = own = Fx.Colour(el is Image ? ((Image)el).Source as BitmapSource : null);
            var v = new DrawingVisual(); // a picture: the graphics card leaves white specks along the edge of a live gradient
            using (var d = v.RenderOpen()) d.DrawRectangle(new RadialGradientBrush(Color.FromArgb(200, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B)), null, new Rect(0, 0, 48, 48));
            var pic = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32); pic.Render(v); pic.Freeze();
            glow.Fill = Goo.Ice(new ImageBrush(pic));
            painted = el is Image == false || ((Image)el).Source != null;
        }
        Loop.Run(Step);
    }
    bool Step(double dt)
    {
        int n = Loop.Steps(dt); bool busy = false;
        for (int i = 0; i < n; i++)
            busy = size.Step(dt / n, 380, Loose ? 25 : 38) | lift.Step(dt / n, 340, Loose ? 23 : 36) | lean.Step(dt / n, 260, Loose ? 20 : 31) | skew.Step(dt / n, 260, Kind == "Jelly" ? 9 : Loose ? 20 : 31) | wob.Step(dt / n, 400, 8.5) | turn.Step(dt / n, 95, 13.5) | shine.Step(dt / n, 260, 32) | hop.Step(dt / n, 90, 19);
        if (hop.To > 0 && !hopping()) hop.To = 0; // dies down from wherever it is
        beat += dt * Math.PI * 2 / .8; double rise = hop.X * (1 - Math.Cos(beat)) / 2, speed = hop.X * Math.Sin(beat) * 9;
        double stretch = Math.Max(-.25, Math.Min(.25, (lift.V + speed) * .0007)); // stretch on the way up, squash on landing
        stretch = Math.Max(-.34, Math.Min(.34, stretch - wob.X)); st.ScaleX = Math.Max(.2, size.X * (1 - stretch)) * Math.Max(.04, Math.Abs(Math.Cos(turn.X * Math.PI))); st.ScaleY = Math.Max(.2, size.X * (1 + stretch));
        rt.Angle = lean.X; kt.AngleX = skew.X; tt.Y = up * (Math.Max(-3, lift.X) + rise);
        glow.Opacity = Goo.Clamp(shine.X) * (Kind == "Neon" ? .55 : 1);
        return Lit(dt) | busy || hop.To > 0;
    }
    bool Lit(double dt) // a glass tube in the icon's colour is switched on: two sparks run round it, it flickers, then it burns steadily
    {
        if (lit < 0) return false;
        if (tube == null) { tube = new Surface { RenderTransformOrigin = el.RenderTransformOrigin, RenderTransform = el.RenderTransform, HorizontalAlignment = el.HorizontalAlignment, VerticalAlignment = el.VerticalAlignment, Margin = el.Margin }; ((Grid)glow.Parent).Children.Add(tube); }
        double old = lit; lit += dt; bool off = shine.To < .05 && shine.X < .02; if (off) lit = -1;
        double g = Goo.Smooth(lit / .3), flick = lit > .3 && lit < .36 || lit > .42 && lit < .46 ? .35 : 1; tube.Opacity = off ? 0 : Goo.Clamp(shine.X) * flick; tube.Width = el.ActualWidth; tube.Height = el.ActualHeight;
        if (!off && old < .32) tube.Paint(delegate(DrawingContext dc)
        {
            double w = el.ActualWidth, h = el.ActualHeight, r = Math.Min(w, h) * .27; if (w < 4 || h < 4) return;
            var round = new RectangleGeometry(new Rect(-3, -3, w + 6, h + 6), r, r).GetFlattenedPathGeometry(.05, ToleranceType.Absolute); var line = new StreamGeometry(); Point p, d;
            using (var c = line.Open()) for (int i = 0; i <= 64; i++) { round.GetPointAtFractionLength((((el.RenderTransformOrigin.Y > .5 ? .625 : .125) + (i / 64.0 - .5) * g) % 1 + 1) % 1, out p, out d); if (i == 0) c.BeginFigure(p, false, false); else c.LineTo(p, true, true); }
            line.Freeze(); var hot = Color.FromRgb((byte)(own.R + (255 - own.R) * .75), (byte)(own.G + (255 - own.G) * .75), (byte)(own.B + (255 - own.B) * .75));
            foreach (var pen in new[] { new { W = 9.0, A = 34, C = own }, new { W = 5.5, A = 80, C = own }, new { W = 3.2, A = 190, C = own }, new { W = 1.4, A = 255, C = hot } }) dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)pen.A, pen.C.R, pen.C.G, pen.C.B)), pen.W) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, line);
        });
        return lit >= 0 && lit < .5;
    }
    // A lone icon (menu tile): reacts only to its own mouse.
    public static void Hover(FrameworkElement zone, Pop p, double grow)
    {
        zone.MouseMove += delegate(object o, MouseEventArgs e) { p.Aim(1, Math.Max(-1, Math.Min(1, e.GetPosition(zone).X / zone.ActualWidth * 2 - 1)), grow); };
        zone.MouseLeave += delegate { p.Aim(0, 0, grow); };
    }
}

// Has a new window really drawn what is in it? Many apps show an empty one first and fill it in later.
// Fed with small pictures of the window, it waits until there is something in it that no longer changes.
public class Painted
{
    int[] was; double first = -1, calm, full = -1;
    public bool Feed(double t, int[] now) // rows of colours, from the top left
    {
        if (first < 0) first = t;
        if (was == null || now.Where((c, i) => Far(c, was[i])).Count() > now.Length * .03) calm = t;
        was = now;
        bool body = Something(now, now.Length / 5), bar = body || Something(now, 0); // below the tool bars, or only in them
        full = !body ? -1 : full < 0 ? t : full;
        return t - calm >= (body ? .15 : bar ? 1 : 1.8) || body && t - full > 1.2; // some apps really are empty, others never stand still
    }
    static bool Something(int[] px, int from) // more than one plain colour?
    {
        var rest = px.Skip(from).ToArray(); int main = rest.GroupBy(c => c & 0xF0F0F0).OrderByDescending(g => g.Count()).First().First();
        return rest.Count(c => Far(c, main)) > rest.Length * .025;
    }
    public static BitmapSource Whole(IntPtr h) // the window as it looks now, without its invisible border; null when Windows has no picture of it, as with some games
    {
        Native.RECT r, f; if (!Native.GetWindowRect(h, out r) || !Native.Frame(h, out f) || f.R - f.L < 60 || f.B - f.T < 60 || f.L < r.L || f.T < r.T || f.R > r.R || f.B > r.B) return null;
        using (var b = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            bool ok; using (var g = System.Drawing.Graphics.FromImage(b)) { var dc = g.GetHdc(); ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
            if (!ok) return null;
            var d = b.LockBits(new System.Drawing.Rectangle(f.L - r.L, f.T - r.T, f.R - f.L, f.B - f.T), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
            try
            {
                var px = new int[1296]; for (int i = 0; i < px.Length; i++) px[i] = System.Runtime.InteropServices.Marshal.ReadInt32(d.Scan0, (int)((i / 48 + .5) / 27 * d.Height) * d.Stride + (int)((i % 48 + .5) / 48 * d.Width) * 4) & 0xFFFFFF;
                return Something(px, 0) ? Goo.Ice(BitmapSource.Create(d.Width, d.Height, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * (d.Height - 1) + d.Width * 4, d.Stride)) : null;
            }
            finally { b.UnlockBits(d); }
        }
    }
    static bool Far(int a, int b) { return Math.Abs((a & 255) - (b & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) > 24; }

    [System.Runtime.InteropServices.DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint how);
    [System.Runtime.InteropServices.DllImport("user32")] internal static extern bool GetClientRect(IntPtr h, out Native.RECT r);
    [System.Runtime.InteropServices.DllImport("user32")] internal static extern bool ClientToScreen(IntPtr h, ref Native.POINT p);
    public static int[] Picture(IntPtr h) // can take as long as the app is busy, so never on our own thread
    {
        const int across = 48, down = 27; Native.RECT r, c; var o = new Native.POINT(); if (!Native.GetWindowRect(h, out r) || !GetClientRect(h, out c) || !ClientToScreen(h, ref o)) return null;
        int w = r.R - r.L, tall = r.B - r.T, x = o.X - r.L, y = o.Y - r.T; if (c.R < across || c.B < down || x < 0 || y < 0 || x + c.R > w || y + c.B > tall) return null; // c: what is inside the title bar and the border
        using (var b = new System.Drawing.Bitmap(w, tall, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            bool ok; using (var g = System.Drawing.Graphics.FromImage(b)) { var dc = g.GetHdc(); ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
            if (!ok) return null;
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, w, tall), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); var px = new int[across * down];
            for (int i = 0; i < px.Length; i++) px[i] = System.Runtime.InteropServices.Marshal.ReadInt32(d.Scan0, (y + (int)((i / across + .5) / down * c.B)) * d.Stride + (x + (int)((i % across + .5) / across * c.R)) * 4) & 0xFFFFFF;
            b.UnlockBits(d); return px;
        }
    }
}

// Launch animation: a drop of water leaves the dock and rises. The app's window is kept out of sight
// behind a picture of the screen as it was, until the drop grows and opens onto it. Nothing is done
// to the app's window itself, so a crash here can never leave it hidden.
public partial class Fx
{
    static Fx current;
    class Bubble { public double X, Y, VX, VY, R, Age, Life; }
    // One window for every launch, hidden in between: making a new one each time held up the click for some 30 ms.
    static Window stage; readonly double Width, Height;
    public static bool Cold { get { return stage == null; } }
    public static void Ready() // makes it ahead of time
    {
        if (stage != null) return;
        // A normal window with a see-through backing: the graphics card composes it. AllowsTransparency
        // would copy the whole screen through the CPU on every frame.
        stage = new Window { WindowStyle = WindowStyle.None, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = false, IsHitTestVisible = false, Title = "Electron launch", Left = -32000, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight };
        stage.SourceInitialized += delegate { var h = new WindowInteropHelper(stage).Handle; HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent; Native.SeeThrough(h, true); };
        stage.Show(); stage.Dispatcher.BeginInvoke((Action)delegate { if (current == null && swap == null && stage != null) stage.Hide(); }, DispatcherPriority.ApplicationIdle);
    }
    public static void Rest() { if (stage == null || current != null || swap != null) return; stage.Close(); stage = null; } // hands its memory back
    readonly Surface view = new Surface(), top = new Surface(); Drip water; Rect area; readonly Color tint; // top: what floats in the water; area: the part of the screen that is drawn
    readonly Random rnd = new Random();
    readonly List<Bubble> bubbles = new List<Bubble>();
    readonly ImageSource icon; readonly ImageBrush behind, lens; readonly ScaleTransform zoom = new ScaleTransform(1.22, 1.22);
    readonly Brush body; readonly Pen rim, glow; static readonly Brush shine = Dock.B("#99FFFFFF"), faint = Dock.B("#26FFFFFF"); static readonly Pen bubbleRim = Goo.Ice(new Pen(Dock.B("#B3FFFFFF"), 1.2));
    readonly Spring x, y, a, b, stretch = new Spring(0), wob = new Spring(0), tail = new Spring(1);
    readonly double dpi; readonly Rect work;
    readonly HashSet<IntPtr> before; readonly IntPtr fgBefore;
    readonly Native.WinEvent heard; readonly IntPtr hook1, hook2; // the delegate must stay referenced while hooked
    const double Size = 64, GiveUp = 8, Thin = 1.1;
    readonly string kind; readonly Point start; // kind: Water drop, Line, Portal, Black hole, Burn, Genie, Shatter, Zoom, Ripple or Grow
    bool taking, dressed; double skin; // Genie: a picture of the new window is being made, is there, and how much of it shows; a is how much its sides still run into the icon, b how far it has come out
    readonly double side, root; // Line: which way is away from the bar, and where the line stands on the icon
    IntPtr me, thumb; Preview.SIZE full; // Grow: a live picture of the new window, drawn by Windows itself
    double t, dir = -Math.PI / 2, spawn, fade; bool look = true, gone; IntPtr win; Rect target;
    Painted paint; bool ready, peeking, splash; double found, next, pulse = .7, opened = -1, gave = -1; // ready: the app has filled its window; opened, gave: when the drop opened, or gave up

    public static Color Colour(BitmapSource s) // the icon's most colourful average
    {
        if (s == null) return Colors.White;
        var b = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(16.0 / s.PixelWidth, 16.0 / s.PixelHeight)), PixelFormats.Bgra32, null, 0);
        var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0);
        double r = 0, g = 0, bl = 0, w = .001;
        for (int i = 0; i < px.Length; i += 4)
        {
            double k = (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) + 4) * px[i + 3];
            bl += px[i] * k; g += px[i + 1] * k; r += px[i + 2] * k; w += k;
        }
        r /= w; g /= w; bl /= w;
        double up = 255 / Math.Max(60, Math.Max(r, Math.Max(g, bl))); // brighten, so dark icons glow too
        return Color.FromRgb((byte)Math.Min(255, r * up), (byte)Math.Min(255, g * up), (byte)Math.Min(255, bl * up));
    }

    // over: a window of ours that is on screen now and must be out of the picture first (the menu).
    public static async void Launch(Image img, string style, Window over = null)
    {
        var from = img == null || img.Source == null ? null : PresentationSource.FromVisual(img);
        if (from == null) return;
        if (current != null) current.Close(); turn++; if (swap != null) swap.Close();
        var px = img.PointToScreen(new Point(img.ActualWidth / 2, img.ActualHeight / 2)); var p = from.CompositionTarget.TransformFromDevice.Transform(px); var dock = Dock.At(px.X, px.Y); var on = dock.Area;
        double dpi = from.CompositionTarget.TransformToDevice.M11; var hide = GlassPanel.Shown.Concat(new[] { dock.Above }).ToList();
        if (over != null) { hide.Add(new WindowInteropHelper(over).Handle); over.Hide(); dock.Unseen(true); } // the bar leaves while the app opens: a picture of it would stay behind as a ghost
        foreach (var q in hide) if (q != IntPtr.Zero) Native.SetWindowDisplayAffinity(q, 0x11); // hidden is not enough: on a busy graphics card it can still be on screen for a moment
        int left = (int)Math.Round(on.X * dpi), top = (int)Math.Round(on.Y * dpi), across = (int)Math.Round(on.Width * dpi), tall = (int)Math.Round(on.Height * dpi); var source = img.Source; double size = img.ActualWidth;
        BitmapSource shot;
        try { shot = await System.Threading.Tasks.Task.Run(() => Glass.Picture(left, top, across, tall)); }
        catch (Exception e) { App.Log(e); return; } // no picture, no animation; the app opens all the same
        finally { if (over != null) dock.Unseen(false); foreach (var q in hide) if (q != IntPtr.Zero) Native.SetWindowDisplayAffinity(q, 0); }
        if (current != null) current.Close(); if (swap != null) swap.Close();
        var f = current = new Fx(source, p, size, dpi, shot, style, on);
        f.Show(over == null ? IntPtr.Zero : dock.Handle);
        Loop.Run(delegate(double dt) { try { return f.Step(dt); } catch { f.Close(); throw; } }); // must never stay behind on the screen
        if (f.water != null) { var b = await System.Threading.Tasks.Task.Run(() => Glass.Blurred(shot)); if (!f.gone) f.soft.ImageSource = b; } // the drop can set off without it
    }

    Fx(ImageSource s, Point from, double size, double scale, BitmapSource shot, string style, Rect on)
    {
        metal = style == "Liquid metal"; if (metal) style = "Water drop";
        kind = Pane.Works || style != "Portal" && style != "Black hole" && style != "Genie" && style != "Burn" ? style : style == "Genie" ? "Grow" : "Ripple"; hole = kind == "Black hole"; burn = kind == "Burn"; origin = (Vector)on.TopLeft; start = from - origin; // everything in here is measured from the corner of its screen
        place = on; Width = on.Width; Height = on.Height;
        icon = s; dpi = scale; var wa = System.Windows.Forms.Screen.GetWorkingArea(new System.Drawing.Point((int)((on.X + on.Width / 2) * dpi), (int)((on.Y + on.Height / 2) * dpi))); work = new Rect(wa.X / dpi - on.X, wa.Y / dpi - on.Y, wa.Width / dpi, wa.Height / dpi);
        x = new Spring(start.X) { To = Width / 2 + (start.X - Width / 2) * .12 }; y = new Spring(start.Y) { To = Height * .46 };
        a = new Spring(size * .55) { To = Size }; b = new Spring(size * .55) { To = Size };
        if (kind == "Water drop") wob.V = .9;
        else if (kind == "Portal" || burn) { a.X = b.X = size * .3; a.To = b.To = burn ? 36 : 44; }
        else if (hole) { a.X = b.X = size * .25; a.To = b.To = 40; }
        else if (kind == "Genie") { side = start.Y > Height / 2 ? -1 : 1; root = start.Y + side * size * .5; a.X = a.To = 1; b.X = 0; b.To = 24; target = new Rect(Width * .2, Height * .15, Width * .6, Height * .6); }
        else if (kind == "Line") { side = start.Y > Height / 2 ? -1 : 1; root = start.Y + side * size * .55; x.To = start.X; a.X = a.To = Thin; b.X = 0; b.To = Height * .13; y.X = y.To = root; }
        else { x.To = start.X; y.To = start.Y + (kind == "Ripple" ? 0 : start.Y > Height / 2 ? -70 : 70); a.To = b.To = kind == "Ripple" ? size * .8 : 34; }
        rest = a.To;
        var c = tint = Colour(s as BitmapSource);
        var full = new Rect(0, 0, Width, Height);
        behind = new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = full };
        lens = new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = full, Transform = zoom };
        Func<byte, Color> tone = al => Color.FromArgb(al, c.R, c.G, c.B);
        body = Goo.Ice(new RadialGradientBrush(new GradientStopCollection { new GradientStop(tone(40), 0), new GradientStop(tone(70), .6), new GradientStop(tone(165), 1) }) { GradientOrigin = new Point(.38, .3) });
        rim = Goo.Ice(new Pen(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), new GradientStop(tone(110), .5), new GradientStop(Color.FromArgb(220, 255, 255, 255), 1) }, 60), 2.4));
        glow = Goo.Ice(new Pen(new SolidColorBrush(tone(60)), 12));
        if (kind == "Portal" || hole) sparks = new[] { 255, 220, 140, 60 }.Select((o, i) => Goo.Ice(new Pen(Goo.Ice(new SolidColorBrush(Color.FromArgb((byte)o, (byte)(c.R + (255 - c.R) * (3 - i) / 4), (byte)(c.G + (255 - c.G) * (3 - i) / 4), (byte)(c.B + (255 - c.B) * (3 - i) / 4)))), 1.9 - i * .25) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round })).ToArray();
        before = new HashSet<IntPtr>(Native.Windows().Select(w => w.H)); fgBefore = Native.GetForegroundWindow();
        if (kind != "Grow" && kind != "Shatter" && Pane.Works)
        {
            soft = new ImageBrush(shot); water = new Drip(Goo.Ice(new ImageBrush(shot)), soft, kind == "Portal" ? Pane.Portal : hole ? Pane.Hole : burn ? Pane.Burn : kind == "Genie" ? Pane.Genie : metal ? Pane.SteelWater : Pane.Water); view.Dye(water);
            water.Set(Drip.Hue, c.R / 255.0, c.G / 255.0, c.B / 255.0, 1); water.Set(Drip.View, Width, Height, 0, 0);
        }
        if (kind == "Shatter") Glaze();
        heard = delegate(IntPtr k, uint e, IntPtr h, int obj, int child, uint th, uint tm) { if (obj == 0) look = true; };
        hook1 = Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, heard, 0, 0, 2); // a window appeared (not our own)
        hook2 = Native.SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2); // another window came to the front
    }
    readonly Rect place; readonly ImageBrush soft;
    void Show(IntPtr behind) // from the menu it opens behind the bar, which stays alive; from the bar itself in front of it
    {
        Ready(); me = new WindowInteropHelper(stage).Handle;
        stage.Left = place.X; stage.Top = place.Y; stage.Width = Width; stage.Height = Height;
        var on = new Grid { Children = { view, top } }; if (deep != null) on.Children.Insert(0, deep); stage.Content = on; stage.Show();
        Native.SetWindowPos(me, behind == IntPtr.Zero ? (IntPtr)(-1) : behind, 0, 0, 0, 0, 0x13); // in front of whatever has come up since the last time
    }
    void Close()
    {
        if (gone) return;
        gone = true; if (thumb != IntPtr.Zero) Preview.DwmUnregisterThumbnail(thumb); Native.UnhookWinEvent(hook1); Native.UnhookWinEvent(hook2);
        behind.ImageSource = lens.ImageSource = null; if (deep != null) deep.Children.Clear(); view.Dye(null); view.Paint(dc => { }); top.Paint(dc => { });
        if (current == this) current = null;
        if (me != IntPtr.Zero) Clear();
    }

    // The first use compiles all of this, which would show as a hitch; done once, unseen, at startup.
    public static void Warm()
    {
        var dot = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgr32, null, new byte[16 * 16 * 4], 64);
        var big = new Rect(0, 0, 20000, 20000); // wherever the middle of the desktop is, it counts as on this screen; else nothing would ever open here
        var f = new Fx(dot, new Point(100, 100), 30, 1, dot, "Water drop", big);
        for (int i = 0; i < 3; i++) f.Step(.016);
        f.win = Native.FindWindow("Progman", null); f.paint = new Painted(); f.Step(.016); f.paint.Feed(0, new int[1296]); f.t = 1; f.ready = true; f.Step(.016);
        f.Close();
        foreach (var k in new[] { "Portal", "Black hole", "Burn", "Genie", "Shatter", "Liquid metal" }) { f = new Fx(dot, new Point(100, 100), 30, 1, dot, k, big); f.Step(.016); f.win = Native.FindWindow("Progman", null); f.t = 1; f.ready = f.taking = f.dressed = true; f.Step(.016); if (k == "Shatter") f.Step(.2); f.Close(); }
        f = new Fx(dot, new Point(100, 100), 30, 1, dot, "Line", big); f.Step(.016); f.win = Native.FindWindow("Progman", null); f.t = 1; f.ready = true; f.Step(.016); f.Close();
        f = new Fx(dot, new Point(100, 100), 30, 1, dot, "Grow", big); f.Step(.016); f.win = Native.FindWindow("Progman", null); f.t = 1; f.ready = true; f.Step(.016); f.Close();
        foreach (var k in new[] { "Enlarge", "Bubble", "Slide", "Doors", "Blinds" }) new Swap(IntPtr.Zero, k, dot, new Rect(0, 0, 800, 600), 1, new Seat { Picture = new Rect(100, 100, 90, 60), Panel = new Rect(90, 80, 110, 90), Glass = Brushes.Gray }, new Point(), IntPtr.Zero, null).Rehearse(new Rect(50, 50, 600, 400));
    }
    readonly Vector origin; double rest; // size of the drop while it waits
    void Blow(double cx, double cy, double w, double h, int n, double speed)
    {
        if (kind != "Water drop") return;
        for (int i = 0; i < n; i++)
        {
            double k = rnd.NextDouble() * Math.PI * 2;
            bubbles.Add(new Bubble { X = cx + Math.Cos(k) * w, Y = cy + Math.Sin(k) * h, VX = Math.Cos(k) * speed * rnd.NextDouble(), VY = Math.Sin(k) * speed * rnd.NextDouble(), R = 2 + rnd.NextDouble() * rnd.NextDouble() * 11, Life = .4 + rnd.NextDouble() * .6 });
        }
    }

    bool Step(double dt)
    {
        if (gone) return false;
        t += dt;
        if (opened < 0 && gave < 0)
        {
            if (win != IntPtr.Zero && !Native.IsWindowVisible(win)) { win = IntPtr.Zero; look = true; idle = 0; } // that was only a loading screen
            if (look) { look = false; Look(); }
            if (win == IntPtr.Zero) idle += dt; else if (t - found > (splash ? 4 : 6)) ready = true; else if (!peeking && t >= next) Peek(win);
        }
        Native.RECT r;
        if (win != IntPtr.Zero && (kind == "Grow" || kind == "Genie" || kind == "Shatter" ? Native.Frame(win, out r) : Native.GetWindowRect(win, out r)) && r.R - r.L > 60 && !Native.IsIconic(win)) target = new Rect(r.L / dpi - origin.X, r.T / dpi - origin.Y, (r.R - r.L) / dpi, (r.B - r.T) / dpi); // follows a window that is still settling
        if (win != IntPtr.Zero && !new Rect(0, 0, Width, Height).Contains(target.X + target.Width / 2, target.Y + target.Height / 2)) { win = IntPtr.Zero; if (gave < 0) gave = t; } // it opened on another screen

        bool drop = kind == "Water drop", grow = kind == "Grow", line = kind == "Line", portal = kind == "Portal" || hole || burn, open = gave < 0 && (opened >= 0 || win != IntPtr.Zero && ready && t > (drop || portal ? .24 : line ? .2 : .1) && (kind != "Genie" || Dressed())), give = gave >= 0 || !open && idle > GiveUp;
        if (open && opened < 0) opened = t; if (give && gave < 0) gave = t;
        if (kind == "Genie") return Pour(dt, open, give);
        if (kind == "Shatter" && open) return Smash(dt);
        if (open)
        {
            if (a.To == rest) { if (drop) wob.V += 1.1; Blow(x.X, y.X, a.X, b.X, 12, 220); }
            if (kind == "Ripple") a.To = b.To = 1.06 * new[] { target.TopLeft, target.TopRight, target.BottomLeft, target.BottomRight }.Max(c => (c - start).Length);
            else if (hole && t - opened < .11) { a.To = b.To = 13; } // it falls in on itself first
            else if (portal) { x.To = target.X + target.Width / 2; y.To = target.Y + target.Height / 2; a.To = b.To = 1.08 * new Vector(target.Width, target.Height).Length / 2; }
            else if (line) // up to the full height first, then to both sides at once
            {
                y.To = target.Y + target.Height / 2; b.To = target.Height / 2 * 1.03;
                if (b.X > b.To * .8) { x.To = target.X + target.Width / 2; a.To = target.Width / 2 * 1.05; }
            }
            else
            {
                x.To = target.X + target.Width / 2; y.To = target.Y + target.Height / 2;
                a.To = target.Width / 2 * (grow ? 1 : 1.14); b.To = target.Height / 2 * (grow ? 1 : 1.14);
            }
        }
        else if (give && a.To != 0) { a.To = b.To = 0; Blow(x.X, y.X, a.X * .7, b.X * .7, 22, 200); }
        int n = Loop.Steps(dt); double h = dt / n;
        for (int i = 0; i < n; i++)
        {
            if (line)
            {
                a.Step(h, 150, 24.5); x.Step(h, 150, 24.5); // alike, so each side goes straight from the icon to the edge of the window
                if (open) { b.Step(h, 420, 41); y.Step(h, 420, 41); } else { b.Step(h, give ? 420 : 150, give ? 41 : 24.5); y.X = root + side * b.X; y.V = side * b.V; }
                continue;
            }
            if (hole && open && a.To < rest) { x.Step(h, 75, 16); y.Step(h, 75, 16); a.Step(h, 1300, 58); b.X = a.X; continue; }
            if (portal) { x.Step(h, open ? 120 : 75, open ? 22 : 16); y.Step(h, open ? 120 : 75, open ? 22 : 16); a.Step(h, open ? 70 : 130, open ? 16.5 : 17); b.X = a.X; continue; }
            if (grow && open) { x.Step(h, 230, 30.5); y.Step(h, 230, 30.5); a.Step(h, 230, 30.5); b.Step(h, 230, 30.5); continue; } // all alike and without a bounce: one even movement
            x.Step(h, open ? 120 : 75, open ? 22 : 16); y.Step(h, open ? 120 : 75, open ? 22 : 16);
            a.Step(h, open ? 115 : 130, open ? 21 : 20); b.Step(h, open ? drop ? 88 : 115 : 130, open ? drop ? 18.5 : 21 : 20); // a drop is wide first, as poured water is
            stretch.Step(h, 220, 24); wob.Step(h, 150, 8); tail.Step(h, 80, 16);
        }
        double speed = Math.Sqrt(x.V * x.V + y.V * y.V), g = open && (!line || a.To != rest) ? Goo.Clamp((a.X - rest) / Math.Max(1, a.To - rest)) : 0, g2 = open ? Goo.Clamp((b.X - rest) / Math.Max(1, b.To - rest)) : 0;
        if (speed > 60) dir = Math.Atan2(y.V, x.V);
        stretch.To = open || !drop ? 0 : Math.Min(.16, speed * .00013); tail.To = open || !drop ? 0 : Math.Min(.6, speed * .00045);
        if (drop && !open && !give && (pulse -= dt) < 0) { pulse = 1.1; wob.Push(.55); } // a slow heartbeat while the app is loading
        if (!portal && kind != "Shatter" && !open && !give && (spawn -= dt) < 0) { spawn = speed > 300 ? .022 : .16; Blow(x.X - Math.Cos(dir) * a.X, y.X - Math.Sin(dir) * a.X, 16, 16, 1, 40); }
        if (grow && open) { Live(g); if (Math.Min(g, g2) > .9985) fade = 1; } // it now lies exactly on the real window
        else if (open && Math.Min(g, g2) > .92) fade += dt / .12;
        if (fade >= 1 || t - Math.Max(opened, gave) > 3 && (open || give) || (give && (line ? b.X : a.X) < 2 && bubbles.Count == 0)) { Close(); return false; }

        foreach (var q in bubbles.ToArray())
        {
            q.Age += dt; if (q.Age > q.Life) { bubbles.Remove(q); continue; }
            if (hole && opened < 0) // it is drawn in, faster the closer it gets
            {
                double dx = x.X - q.X, dy = y.X - q.Y, far = Math.Sqrt(dx * dx + dy * dy), pull = 300000 / Math.Max(900, far * far); if (far < a.X) { bubbles.Remove(q); continue; }
                q.VX += (dx * pull - q.VX) * dt; q.VY += (dy * pull - q.VY) * dt; q.X += (q.VX + x.V) * dt; q.Y += (q.VY + y.V) * dt; continue; // and goes along with it
            }
            q.VX *= 1 - 3 * dt; q.VY = q.VY * (1 - 2 * dt) + (metal ? 900 : -260) * dt; q.X += (q.VX + (metal ? 0 : Math.Sin(q.Age * 11 + q.R) * 22)) * dt; q.Y += q.VY * dt; // up, like air in water; metal falls
        }
        if (portal) { if (hole) Swallow(dt, g, open); else if (burn) Blaze(dt, g, open); else Whirl(dt, g, open); return true; }
        if (water == null) { view.Paint(dc => Draw(dc, g, g2)); return true; }
        Shine(Math.Min(g, g2)); double clear = 1 - Goo.Smooth(Math.Min(g, g2) * (kind == "Ripple" ? 5 : 2.1));
        top.Paint(dc => { dc.PushOpacity(1 - Goo.Clamp(fade)); if (clear > .01 && !line) { dc.PushOpacity(clear); Icon(dc); dc.Pop(); } Bubbles(dc); dc.Pop(); });
        return true;
    }

    void Within(Rect now) { if (win != IntPtr.Zero || opened >= 0) now = new Rect(0, 0, Width, Height); if (now == area) return; area = now; view.Paint(dc => dc.DrawRectangle(nothing, null, now)); water.Set(Drip.Area, now.X, now.Y, now.Width, now.Height); } // until there is a window to hide, only the thing itself is drawn
    void Conceal() { var hide = target; hide.Inflate(14, 14); hide.Intersect(work); if (win == IntPtr.Zero || hide.IsEmpty) water.Set(Drip.Hide, 0, 0, 0, 0); else water.Set(Drip.Hide, hide.Left, hide.Top, hide.Right, hide.Bottom); } // a little wider: the window's shadow
    void Whirl(double dt, double m, bool open) // Portal
    {
        double reach = 60 + Math.Min(420, a.X * 1.3), all = Math.Ceiling(a.X + reach + 12), shut = opened < 0 ? 1 : 1 - Goo.Smooth((t - opened) / .13), speed = Goo.Clamp(a.V / 3000);
        Within(new Rect(Math.Floor(x.X) - all, Math.Floor(y.X) - all, 2 * all, 2 * all)); Conceal();
        water.Set(Drip.Drop, x.X, y.X, Math.Max(1, a.X), reach);
        water.Set(Drip.Form, (1.5 - .9 * m) * (1 - Goo.Smooth((m - .45) / .47)), shut, (1 - Goo.Smooth((m - .7) / .3)) * Goo.Smooth(t / .12), (1 - Goo.Clamp(fade)) * Goo.Clamp(a.X / 6));
        water.Set(Drip.Sway, 3 + 10 * speed, speed, 0, 0); water.Set(Drip.Phase, t * 4.6 % (2 * Math.PI), -t * 6.1 % (2 * Math.PI), t * 7.7 % (2 * Math.PI), t * 2.2 % (2 * Math.PI)); water.Set(Drip.Tail, 0, 0, 0, dpi);
        for (spawn -= dt; spawn < 0 && m < .8; spawn += open ? .004 : .009) // sparks fly off the ring
        {
            double k = rnd.NextDouble() * Math.PI * 2, c = Math.Cos(k), s = Math.Sin(k), v = 160 + rnd.NextDouble() * 420, o = 40 + rnd.NextDouble() * 160 + a.V * .5;
            if (bubbles.Count < 90 && a.X > 8) bubbles.Add(new Bubble { X = x.X + c * a.X, Y = y.X + s * a.X, VX = x.V + s * v + c * o, VY = y.V - c * v + s * o, Life = .18 + rnd.NextDouble() * .38 });
        }
        top.Paint(delegate(DrawingContext dc)
        {
            if (shut > .01) { dc.PushOpacity(shut * Goo.Smooth(t / .08)); double p = Math.Max(0, Math.Min(a.X * 1.05, 46)); dc.DrawImage(icon, new Rect(x.X - p / 2, y.X - p / 2, p, p)); dc.Pop(); }
            foreach (var q in bubbles) dc.DrawLine(sparks[(int)(3.99 * q.Age / q.Life)], new Point(q.X, q.Y), new Point(q.X - q.VX * .022, q.Y - q.VY * .022));
        });
    }
    const double Tilt = -.3, Flat = .27; // how the disc lies
    void Swallow(double dt, double m, bool open) // Black hole
    {
        double reach = 120 + Math.Min(300, a.X * 1.4), all = Math.Ceiling(a.X + reach + 12), since = opened < 0 ? 0 : t - opened, shut = 1 - Goo.Smooth((since - .1) / .09), speed = Goo.Clamp(a.V / 3000), disc = Goo.Smooth((t - .06) / .3) * (1 - Goo.Smooth((since - .07) / .1)), c = Math.Cos(Tilt), s = Math.Sin(Tilt), tick = 2 * Math.PI;
        Within(new Rect(Math.Floor(x.X) - all, Math.Floor(y.X) - all, 2 * all, 2 * all)); Conceal();
        water.Set(Drip.Drop, x.X, y.X, Math.Max(1, a.X), reach);
        water.Set(Drip.Form, .7 * shut, shut, (1 - Goo.Smooth((m - .7) / .3)) * Goo.Smooth(t / .12), (1 - Goo.Clamp(fade)) * Goo.Clamp(a.X / 6));
        water.Set(Drip.Sway, (since < .1 ? 2.6 : Math.Min(2.6, 12000 / (a.X * a.X) + .1)) * Goo.Smooth(t / .2) * (1 - Goo.Smooth((m - .45) / .47)), speed, disc, 1.6 + 26 * speed);
        double turn = t * 7 + since * 40; water.Set(Drip.Phase, turn % tick, turn * 1.7 % tick, turn * 2.3 % tick, turn * 3.1 % tick); water.Set(Drip.Tail, c, s, Flat, dpi);
        for (spawn -= dt; spawn < 0 && m < .8; spawn += open ? .004 : .011)
        {
            double k = rnd.NextDouble() * tick, u = Math.Cos(k), w = Math.Sin(k);
            if (bubbles.Count >= 90 || a.X < 12) continue;
            if (since > .1) { double o = 60 + rnd.NextDouble() * 200 + a.V * .5; bubbles.Add(new Bubble { X = x.X + u * a.X, Y = y.X + w * a.X, VX = u * o, VY = w * o, Life = .18 + rnd.NextDouble() * .38 }); continue; } // thrown out by the burst
            double far = a.X * (3.1 + rnd.NextDouble() * 1.4), px = u * far, py = w * far * Flat, v = 230 + rnd.NextDouble() * 90, vx = -w * v, vy = u * v * Flat; // from the rim of the disc
            if (open) continue; bubbles.Add(new Bubble { X = x.X + px * c - py * s, Y = y.X + px * s + py * c, VX = vx * c - vy * s, VY = vx * s + vy * c, Life = .35 + rnd.NextDouble() * .4 });
        }
        top.Paint(delegate(DrawingContext dc)
        {
            double fall = Goo.Smooth(since / .1), wide = Goo.Smooth((t - .1) / .4) * 2.5 * a.X * (1 - fall), k = t * 4.4 + fall * 2.5 + 1.2, px = Math.Cos(k) * wide, py = Math.Sin(k) * wide * Flat, p = Math.Min(a.X * 2.2, 30 - 6 * Goo.Smooth(t / .4)) * (1 + .22 * Math.Sin(k)) * (1 - fall); // the icon goes round it, and is swallowed in the end
            double see = Goo.Smooth(t / .08) * (py > 0 || wide < a.X ? 1 : Goo.Smooth((Math.Abs(px) - a.X * .7) / (a.X * .5)));
            if (since < .1 && p > 1 && see > .01) { dc.PushOpacity(see * (1 - Goo.Clamp(fade))); dc.DrawImage(icon, new Rect(x.X + px * c - py * s - p / 2, y.X + px * s + py * c - p / 2, p, p)); dc.Pop(); }
            foreach (var q in bubbles) dc.DrawLine(sparks[(int)(3.99 * q.Age / q.Life)], new Point(q.X, q.Y), new Point(q.X - q.VX * .022, q.Y - q.VY * .022));
        });
    }
    static readonly Brush bead = Goo.Ice(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), new GradientStop(Dock.B("#FFB9C0C9").Color, .3), new GradientStop(Dock.B("#FF23252B").Color, .72), new GradientStop(Dock.B("#FF9AA2AD").Color, 1) }) { GradientOrigin = new Point(.33, .28) });
    readonly bool hole, metal, burn; readonly Pen[] sparks;
    static readonly Pen[] embers = new[] { "#FFFFF0C8", "#F0FFB454", "#B4FF6A1E", "#50C03010" }.Select((c, i) => Goo.Ice(new Pen(Dock.B(c), 2.8 - i * .4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round })).ToArray();
    void Blaze(double dt, double m, bool open) // Burn
    {
        double ragged = Math.Min(230, 14 + a.X * .5), all = Math.Ceiling(a.X + ragged + 150), shut = opened < 0 ? 1 : 1 - Goo.Smooth((t - opened) / .12);
        Within(new Rect(Math.Floor(x.X) - all, Math.Floor(y.X) - all, 2 * all, 2 * all)); Conceal();
        water.Set(Drip.Drop, x.X, y.X, Math.Max(1, a.X), 110);
        water.Set(Drip.Form, ragged, shut, (1 - Goo.Smooth((m - .84) / .16)) * Goo.Smooth(t / .12), (1 - Goo.Clamp(fade)) * Goo.Clamp(a.X / 6));
        water.Set(Drip.Phase, t * .7, -t * 2.6, -t * .4, t * 1.7); water.Set(Drip.Tail, 0, 0, 0, dpi);
        for (spawn -= dt; spawn < 0 && m < .85; spawn += open ? .0045 : .028) // sparks go up from the edge
        {
            double k = rnd.NextDouble() * Math.PI * 2, c = Math.Cos(k), s = Math.Sin(k), o = 20 + rnd.NextDouble() * 90 + a.V * (.3 + .5 * rnd.NextDouble());
            if (bubbles.Count < 90 && a.X > 8) bubbles.Add(new Bubble { X = x.X + c * a.X, Y = y.X + s * a.X, VX = x.V + c * o, VY = y.V * .6 + s * o - 60 - rnd.NextDouble() * 160, R = rnd.NextDouble() * 6, Life = open ? .16 + rnd.NextDouble() * .34 : .35 + rnd.NextDouble() * .6 });
        }
        top.Paint(delegate(DrawingContext dc)
        {
            if (shut > .01) { dc.PushOpacity(shut * Goo.Smooth(t / .08)); double p = Math.Max(0, Math.Min(a.X * 1.15, 42)); dc.DrawImage(icon, new Rect(x.X - p / 2, y.X - p / 2, p, p)); dc.Pop(); }
            foreach (var q in bubbles) dc.DrawLine(embers[(int)(3.99 * q.Age / q.Life)], new Point(q.X, q.Y), new Point(q.X - q.VX * .02, q.Y - q.VY * .02));
        });
    }

    // Shatter: the icon is flung at the screen as at a pane of glass, which cracks and falls out of its frame. The splinters are solid, in one mesh for the graphics card.
    class Shard { public Point At; public Vector[] Rim; public double VX, VY, VZ, Spin, Lie, Tumble, Wait; }
    Viewport3D deep; readonly MeshGeometry3D faces = new MeshGeometry3D(), sides = new MeshGeometry3D(); List<Shard> pane; Rect frame; Point from; Geometry cracks; double wide; const double Hit = .15, Thick = 7, Eye = 2600;
    static readonly Pen crack = Goo.Ice(new Pen(Dock.B("#A0FFFFFF"), 1.1));
    static readonly Brush bang = Goo.Ice(new RadialGradientBrush(Color.FromArgb(210, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)));
    void Glaze()
    {
        var picture = new ImageBrush(behind.ImageSource) { ViewportUnits = BrushMappingMode.Absolute }; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.Linear); var shine = new SpecularMaterial(Dock.B("#C8FFFFFF"), 60);
        var front = Goo.Ice(new MaterialGroup { Children = { new DiffuseMaterial(picture), shine } }); var rim1 = Goo.Ice(new MaterialGroup { Children = { new DiffuseMaterial(Dock.B("#FFC8DCE6")), shine } });
        double n = 1 / Math.Sqrt(.66 * .66 + .6 * .6 + .45 * .45); var all = new Model3DGroup { Children = { new AmbientLight(Color.FromRgb(138, 138, 138)), new DirectionalLight(Colors.White, new Vector3D(.66 * n, -.6 * n, -.45 * n)), new GeometryModel3D(sides, rim1) { BackMaterial = rim1 }, new GeometryModel3D(faces, front) { BackMaterial = front } } }; // together the two lights leave a splinter that has not moved yet just as it was
        faces.Positions = new Point3DCollection { Deep(0, 0, 0), Deep(1, 0, 0), Deep(0, 1, 0) }; faces.TextureCoordinates = new PointCollection { new Point(0, 0), new Point(1 / Width, 0), new Point(0, 1 / Height) }; // one pixel of it, so that the picture is on the graphics card before it is needed
        deep = new Viewport3D { IsHitTestVisible = false, Width = Width, Height = Height, Camera = new PerspectiveCamera(new Point3D(0, 0, Eye), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(Width / 2 / Eye) * 180 / Math.PI) { NearPlaneDistance = 100, FarPlaneDistance = 9000 }, Children = { new ModelVisual3D { Content = all } } };
    }
    Point3D Deep(double px, double py, double z) { return new Point3D(px - Width / 2, Height / 2 - py, z); }
    public static List<Point> Cut(IEnumerable<Point> shape, Rect r) // what of a shape with straight sides lies within r
    {
        var p = shape.ToList();
        for (int side = 0; side < 4 && p.Count > 0; side++)
        {
            Func<Point, double> into = q => side == 0 ? q.X - r.Left : side == 1 ? r.Right - q.X : side == 2 ? q.Y - r.Top : r.Bottom - q.Y; var next = new List<Point>();
            for (int i = 0; i < p.Count; i++)
            {
                Point u = p[i], v = p[(i + 1) % p.Count]; double du = into(u), dv = into(v);
                if (du >= 0) next.Add(u); if (du >= 0 != dv >= 0) next.Add(u + (v - u) * (du / (du - dv)));
            }
            p = next;
        }
        return p;
    }
    void Crack()
    {
        const int spokes = 13, rings = 5; frame = target; frame.Inflate(14, 14); frame.Intersect(work); if (frame.IsEmpty) frame = target; from = new Point(x.X, y.X); pane = new List<Shard>();
        var c = new Point(target.X + target.Width / 2, target.Y + target.Height / 2); wide = 1.3 * new Vector(frame.Width, frame.Height).Length / 2 + (c - new Point(frame.X + frame.Width / 2, frame.Y + frame.Height / 2)).Length;
        var turn = Enumerable.Range(0, spokes).Select(i => (i + rnd.NextDouble() * .7) * 2 * Math.PI / spokes).ToArray(); var uv = new PointCollection(); var fi = new Int32Collection(); var si = new Int32Collection(); var lines = new StreamGeometry();
        var at = new Point[rings + 1, spokes]; for (int j = 0; j <= rings; j++) for (int i = 0; i < spokes; i++) { double k = turn[i] + (j == 0 || j == rings ? 0 : (rnd.NextDouble() - .5) * .16), f = wide * Math.Pow(j / (double)rings, 1.5) * (j == rings ? 1 : .8 + .4 * rnd.NextDouble()); at[j, i] = c + new Vector(Math.Cos(k), Math.Sin(k)) * f; }
        using (var d = lines.Open()) for (int j = 0; j < rings; j++) for (int i = 0; i < spokes; i++)
        {
            int n = (i + 1) % spokes; Point p = at[j, i], q = at[j, n], u = at[j + 1, n], v = at[j + 1, i];
            foreach (var piece in j == 0 ? new[] { new[] { p, u, v } } : rnd.Next(5) < 2 ? new[] { new[] { p, q, u, v } } : rnd.Next(2) == 0 ? new[] { new[] { p, q, u }, new[] { p, u, v } } : new[] { new[] { p, q, v }, new[] { q, u, v } })
            {
                var e = Cut(piece, frame); if (e.Count < 3) continue; d.BeginFigure(e[0], false, true); d.PolyLineTo(e.Skip(1).ToList(), true, true);
                var mid = new Point(e.Average(w => w.X), e.Average(w => w.Y)); var away = mid - c; double far = away.Length / wide; if (away.Length > 0) away.Normalize(); double push = (330 - 200 * far) * (.6 + .8 * rnd.NextDouble());
                for (int g = 0; g < e.Count; g++) { if (g > 1) { fi.Add(uv.Count - g); fi.Add(uv.Count - 1); fi.Add(uv.Count); } uv.Add(new Point(e[g].X / Width, e[g].Y / Height)); }
                for (int g = 0, b = si.Count / 6 * 4; g < e.Count; g++, b += 4) foreach (int o in new[] { 0, 1, 2, 0, 2, 3 }) si.Add(b + o);
                pane.Add(new Shard { At = mid, Rim = e.Select(w => w - mid).ToArray(), VX = away.X * push, VY = away.Y * push - 90 * rnd.NextDouble(), VZ = 250 + 900 * rnd.NextDouble() * (1 - .5 * far), Spin = (rnd.NextDouble() - .5) * 3.3, Lie = rnd.NextDouble() * Math.PI * 2, Tumble = 2 + rnd.NextDouble() * 5, Wait = .05 + far * .13 + rnd.NextDouble() * .05 });
            }
        }
        cracks = Goo.Ice(lines); Fall(0); faces.TextureCoordinates = Goo.Ice(uv); faces.TriangleIndices = Goo.Ice(fi); sides.TriangleIndices = Goo.Ice(si);
    }
    void Fall(double hit)
    {
        var f = new Point3DCollection(pane.Count * 4); var e = new Point3DCollection(pane.Count * 16);
        foreach (var s in pane)
        {
            double age = Math.Max(0, hit - s.Wait), t1 = age * s.Tumble, ct = Math.Cos(t1), st = Math.Sin(t1), lx = Math.Cos(s.Lie), ly = Math.Sin(s.Lie), cs = Math.Cos(s.Spin * age), ss = Math.Sin(s.Spin * age), px = s.At.X + s.VX * age, py = s.At.Y + s.VY * age + 1250 * age * age, pz = s.VZ * age;
            Func<Vector, double, Point3D> put = delegate(Vector o, double d) // turned over around a line through its middle, then around the way we look
            {
                double a = o.X * lx + o.Y * ly, b = o.Y * lx - o.X * ly, b1 = b * ct - d * st, ox = a * lx - b1 * ly, oy = a * ly + b1 * lx; return Deep(px + ox * cs - oy * ss, py + ox * ss + oy * cs, pz + b * st + d * ct);
            };
            for (int i = 0; i < s.Rim.Length; i++) { Point3D p = put(s.Rim[i], 0); f.Add(p); if (age > 0) { Vector v = s.Rim[(i + 1) % s.Rim.Length]; e.Add(p); e.Add(put(v, 0)); e.Add(put(v, -Thick)); e.Add(put(s.Rim[i], -Thick)); } else for (int k = 0; k < 4; k++) e.Add(p); }
        }
        f.Freeze(); e.Freeze(); faces.Positions = f; sides.Positions = e;
    }
    bool Smash(double dt)
    {
        if (pane == null) Crack();
        double since = t - opened, k = Goo.Clamp(since / Hit), hit = since - Hit; if (hit > .95) { Close(); return false; }
        if (hit >= 0) { Fall(hit); deep.Opacity = 1 - Goo.Smooth((hit - .6) / .35); }
        view.Paint(delegate(DrawingContext dc)
        {
            var c = new Point(target.X + target.Width / 2, target.Y + target.Height / 2);
            if (hit < 0) dc.DrawRectangle(behind, null, frame);
            else if (hit < .2) { double r = wide * Goo.Smooth(hit / .07) + 1; dc.PushClip(Goo.Ice(new EllipseGeometry(c, r, r))); dc.PushOpacity(1 - Goo.Smooth((hit - .07) / .13)); dc.DrawGeometry(null, crack, cracks); dc.Pop(); dc.Pop(); } // the cracks run out to the edge first
            double go = k * k, size = 2 * (27 + 40 * Goo.Smooth(k)) * (hit > 0 ? 1 - .5 * Goo.Smooth(hit / .1) : 1), gone1 = Goo.Smooth(hit / .1), px = from.X + (c.X - from.X) * go, py = from.Y + (c.Y - from.Y) * go;
            if (gone1 < 1) { dc.PushOpacity(1 - gone1); dc.PushTransform(Goo.Ice(new RotateTransform(-14 * go, px, py))); dc.DrawImage(icon, new Rect(px - size / 2, py - size / 2, size, size)); dc.Pop(); dc.Pop(); }
            double flash = hit < 0 ? 0 : 1 - Goo.Smooth(hit / .22); if (flash > .01) { double r = 60 + 900 * hit; dc.PushOpacity(flash); dc.DrawEllipse(bang, null, c, r, r); dc.Pop(); }
        });
        return true;
    }
    bool Dressed() // Genie: is there a picture of the window yet?
    {
        if (!taking) { taking = true; Dress(win); }
        return dressed;
    }
    async void Dress(IntPtr h)
    {
        BitmapSource s = null; try { s = await System.Threading.Tasks.Task.Run(() => Painted.Whole(h)); } catch (Exception e) { App.Log(e); }
        if (gone) return; if (s != null && h == win) { water.SetValue(Drip.Skin, Goo.Ice(new ImageBrush(s))); skin = .001; } dressed = true;
    }
    bool Pour(double dt, bool open, bool give) // Genie
    {
        double mouth = side < 0 ? root : Height - root, from = side < 0 ? target.Top : Height - target.Bottom, drop = Math.Max(40, mouth - from); // heights count towards the bar
        b.To = open ? drop : give ? 0 : 24 + 5 * Math.Sin(t * 6); a.To = open && b.X > drop * .5 ? 0 : 1; if (skin > 0) skin = Math.Min(1, skin + dt / .09);
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) { b.Step(dt / n, open ? 170 : 200, open ? 26 : 28); a.Step(dt / n, 300, 34); }
        bool there = open && drop - b.X < 2.5 && a.X < .01; if (there) fade += dt / .1;
        if (fade >= 1 || t - Math.Max(opened, gave) > 3 && (open || give) || give && b.X < 1) { Close(); return false; }
        Within(new Rect(Math.Floor(start.X) - 60, Math.Floor(side < 0 ? root - 90 : root - 4), 120, 94)); Conceal();
        double live = Goo.Smooth(1.2 * Math.Max(Goo.Clamp(a.X), Goo.Clamp(b.V / 900)));
        water.Set(Drip.Drop, target.Left, from, target.Right, from + target.Height);
        water.Set(Drip.Form, Goo.Clamp(a.X), drop - b.X, 1 - Goo.Smooth((b.X / drop - .6) / .4), win != IntPtr.Zero ? 1 - Goo.Clamp(fade) : Goo.Clamp(b.X / 8));
        water.Set(Drip.Sway, start.X, mouth, 15, -side); water.Set(Drip.Phase, Math.Min(16, Math.Abs(b.V) * .006), -t * 13 % (2 * Math.PI), open ? Math.Min(90, Math.Abs(b.V) * .03) : 0, live); water.Set(Drip.Tail, 0, skin, 0, dpi);
        return true;
    }

    void Shine(double m) // the same shape as in Draw, for the graphics card; m: how far it has opened
    {
        bool all = win != IntPtr.Zero || opened >= 0; double reach = Math.Max(a.X, b.X) * (kind == "Line" ? 1.1 : 2) + (kind == "Line" ? 110 : 60); // until there is a window to hide, only the drop itself is drawn
        var now = all ? new Rect(0, 0, Width, Height) : new Rect(Math.Floor(x.X) - Math.Ceiling(reach), Math.Floor(y.X) - Math.Ceiling(reach), 2 * Math.Ceiling(reach), 2 * Math.Ceiling(reach));
        if (now != area) { area = now; view.Paint(dc => dc.DrawRectangle(nothing, null, now)); water.Set(Drip.Area, now.X, now.Y, now.Width, now.Height); }
        double calm = kind == "Water drop" ? 1 - .72 * m : 0, s3 = wob.X * .16;
        if (metal) water.Set(Drip.View, Width, Height, t * 2.2, 0);
        water.Set(Drip.Drop, x.X, y.X, Math.Max(.5, a.X), Math.Max(.5, b.X));
        water.Set(Drip.Form, kind == "Zoom" ? 4.5 + 8.5 * m : kind == "Ripple" ? 2 : 2 + 11 * m * m, 1 - Goo.Smooth(m * (kind == "Ripple" ? 5 : metal ? 1.6 : 2.1)), 1 - Goo.Smooth((m - .55) / .45), 1 - Goo.Clamp(fade));
        water.Set(Drip.Sway, calm * stretch.X, calm * s3, calm * (.022 + s3 * .5), calm * .016);
        if (kind == "Line")
        {
            double run = t % 1.1 / 1.1, thin = 1 - Goo.Smooth((a.X - Thin) / 70); // a spark climbs the line while the app is loading
            water.Set(Drip.Form, -Math.Min(Math.Min(a.X, Math.Max(.5, b.X)), 10), thin, 1 - Goo.Smooth((m - .72) / .28), 1 - Goo.Clamp(fade));
            water.Set(Drip.Sway, side * b.X * (2.4 * run - 1.2), 1.6 * thin, 0, 0);
            water.Set(Drip.Hue, tint.R / 255.0, tint.G / 255.0, tint.B / 255.0, Goo.Smooth(t / .12) * (1 - Goo.Smooth((m - .5) / .5)));
        }
        water.Set(Drip.Phase, -2 * dir, t * 5 % (2 * Math.PI), -t * 3.4 % (2 * Math.PI), t * 2.3 % (2 * Math.PI) - Math.PI / 2);
        water.Set(Drip.Tail, Math.Cos(dir), Math.Sin(dir), tail.X, dpi);
        var hide = target; hide.Inflate(14, 14); hide.Intersect(work); // a little wider: the window's shadow
        if (win == IntPtr.Zero || hide.IsEmpty) water.Set(Drip.Hide, 0, 0, 0, 0); else water.Set(Drip.Hide, hide.Left, hide.Top, hide.Right, hide.Bottom);
    }
    static readonly Brush nothing = Goo.Ice(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
    void Icon(DrawingContext dc) { double p = Math.Max(0, Math.Min(a.X * .74, 190) * (1 + wob.X * .1)); dc.DrawImage(icon, new Rect(x.X - p / 2, y.X - p / 2 + Math.Sin(t * 3.2) * 2, p, p)); } // on its way to nothing it swings a little past it
    void Bubbles(DrawingContext dc)
    {
        foreach (var q in bubbles)
        {
            double k = 1 - q.Age / q.Life, r = q.R * Math.Min(1, q.Age * 14 + .2);
            dc.PushOpacity(k); dc.DrawEllipse(metal ? bead : faint, metal ? null : bubbleRim, new Point(q.X, q.Y), r, r); dc.Pop();
        }
    }
    void Live(double g)
    {
        if (thumb == IntPtr.Zero && (Preview.DwmRegisterThumbnail(me, win, out thumb) != 0 || Preview.DwmQueryThumbnailSourceSize(thumb, out full) != 0)) return;
        var p = new Preview.THUMB { flags = 1 | 4 | 8, visible = 1, opacity = (byte)(255 * Goo.Smooth(g * 5)) };
        double w = a.X, h = Math.Min(b.X, a.X * full.H / Math.Max(1, full.W)); if (g > .9) h = b.X; // keeps its shape on the way
        p.dest = new Native.RECT { L = (int)Math.Round((x.X - w) * dpi), T = (int)Math.Round((y.X - h) * dpi), R = (int)Math.Round((x.X + w) * dpi), B = (int)Math.Round((y.X + h) * dpi) };
        Preview.DwmUpdateThumbnailProperties(thumb, ref p);
    }
    void DrawGrow(DrawingContext dc, double g)
    {
        if (win != IntPtr.Zero) { var hide = target; hide.Inflate(14, 14); hide.Intersect(work); if (!hide.IsEmpty) dc.DrawRectangle(behind, null, hide.Width > 0 ? hide : target); }
        double k = 1 - Goo.Smooth(g * 6), s = Math.Min(a.X, 60); if (k < .01) return;
        var at = new Rect(x.X - s, y.X - s + (win == IntPtr.Zero ? Math.Sin(t * 4) * 3 * Goo.Smooth(t / .5) : 0), 2 * s, 2 * s); double i = s * .42;
        dc.PushOpacity(k * Goo.Clamp(t / .08)); dc.DrawRoundedRectangle(lens, null, at, s * .45, s * .45); dc.DrawRoundedRectangle(body, rim, at, s * .45, s * .45);
        at.Inflate(-i, -i); dc.DrawImage(icon, at); dc.Pop();
    }

    void Draw(DrawingContext dc, double g, double g2)
    {
        if (kind == "Grow" || kind == "Shatter") { DrawGrow(dc, g); return; }
        double m = Math.Min(g, g2), calm = kind == "Water drop" ? 1 - .72 * m : 0, square = kind == "Zoom" ? 4.5 + 8.5 * m : kind == "Ripple" ? 2 : 2 + 11 * m * m, s2 = stretch.X, s3 = wob.X * .16, tl = tail.X;
        var c = new Point(x.X, y.X); bool line = kind == "Line"; double corner = Math.Min(Math.Min(a.X, b.X), 10);
        var drop = line ? (Geometry)Goo.Ice(new RectangleGeometry(new Rect(x.X - a.X, y.X - Math.Max(0, b.X), 2 * a.X, 2 * Math.Max(0, b.X)), corner, corner)) : Goo.Blob(c, a.X, b.X, square, delegate(double k)
        {
            double back = Math.Max(0, -Math.Cos(k - dir));
            return calm * (s2 * Math.Cos(2 * (k - dir)) + s3 * Math.Cos(3 * k + t * 5) + (.022 + s3 * .5) * Math.Cos(4 * k - t * 3.4) + .016 * Math.Sin(2 * k + t * 2.3)) + tl * Math.Pow(back, 7);
        }, 96);
        dc.PushOpacity(1 - Goo.Clamp(fade));
        if (win != IntPtr.Zero)
        {
            var hide = target; hide.Inflate(14, 14); hide.Intersect(work); // a little wider: the window's shadow
            if (!hide.IsEmpty) dc.DrawGeometry(behind, null, Goo.Ice(new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(hide), drop } }));
        }
        double water = 1 - Goo.Smooth(m * (kind == "Ripple" ? 5 : 2.1)); // the drop clears as it opens
        if (line) { dc.PushOpacity(1 - Goo.Smooth((a.X - Thin) / 70)); dc.DrawGeometry(Brushes.White, null, drop); dc.Pop(); }
        else if (water > .01)
        {
            zoom.CenterX = c.X; zoom.CenterY = c.Y;
            dc.PushOpacity(water);
            dc.DrawGeometry(lens, null, drop); dc.DrawGeometry(body, null, drop);
            Icon(dc);
            dc.PushTransform(new RotateTransform(-32, c.X, c.Y));
            dc.DrawEllipse(shine, null, new Point(c.X, c.Y - b.X * .72), a.X * .34, b.X * .085);
            dc.DrawEllipse(faint, null, new Point(c.X, c.Y + b.X * .76), a.X * .4, b.X * .07);
            dc.Pop(); dc.Pop();
        }
        dc.PushOpacity(1 - Goo.Smooth((m - .55) / .45));
        dc.DrawGeometry(null, glow, drop); dc.DrawGeometry(null, rim, drop);
        dc.Pop();
        Bubbles(dc);
        dc.Pop();
    }

    double idle; // how long there has been no window at all
    async void Peek(IntPtr h)
    {
        peeking = true; int[] px = null;
        try { px = await System.Threading.Tasks.Task.Run(() => Painted.Picture(h)); } catch (Exception e) { App.Log(e); }
        peeking = false; next = t + .07;
        if (!gone && h == win && px != null && paint.Feed(t, px) && !splash) ready = true;
    }
    void Look() // has the app shown a window yet, or a better one?
    {
        IntPtr h = Native.GetForegroundWindow(); Native.RECT r; bool small = false;
        var fresh = Native.Windows().Where(w => !before.Contains(w.H)).OrderBy(w => Splash(w.H)).FirstOrDefault();
        if (fresh != null) { h = fresh.H; small = Splash(h); } // also right for apps that only wake up a window they already had
        else if (h == fgBefore || !before.Contains(h)) return;
        if (h == win || Native.IsIconic(h) || !Native.GetWindowRect(h, out r) || r.R - r.L <= 60 || r.B - r.T <= 60) return;
        win = h; splash = small; found = t; next = 0; ready = false; paint = new Painted();
    }
    bool Splash(IntPtr h) // a loading screen: small, without a title bar, and nothing on it to minimise or resize it with
    {
        int s = Native.GetWindowLong(h, -16); Native.RECT r;
        return (s & 0xC00000) != 0xC00000 && (s & 0x60000) == 0 && Native.GetWindowRect(h, out r) && r.R - r.L < Width * dpi * .6 && r.B - r.T < Height * dpi * .7;
    }
}
