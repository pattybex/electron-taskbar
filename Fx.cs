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
    public static bool Loose; // the bouncy setting
    public double Held; // stays at least this lifted, while its preview is out
    readonly Spring shine = new Spring(0), size = new Spring(1), lift = new Spring(0), lean = new Spring(0), skew = new Spring(0), hop = new Spring(0);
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
        near = Math.Max(near, Held); size.To = 1 + near * grow; lift.To = near * near * grow * 14; shine.To = near * near * .75;
        lean.To = grow == 0 ? 0 : side * (Loose ? 8 : 2.5) * near; skew.To = grow == 0 ? 0 : side * (Loose ? -6 : -1.5) * near;
        Wake();
    }
    public void Kick(double force) { if (!Loose) force *= .55; lift.Push(force); size.Push(-force * .012); if (Loose) lean.Push(force * .7); Wake(); }
    public void Hop(Func<bool> on) { hopping = on; hop.To = Loose ? 15 : 9; if (hop.X == 0) beat = 0; Wake(); } // up and down in one even wave for as long as on() says so
    void Wake()
    {
        if (!painted)
        {
            var c = Fx.Colour(el is Image ? ((Image)el).Source as BitmapSource : null);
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
            busy = size.Step(dt / n, 380, Loose ? 25 : 38) | lift.Step(dt / n, 340, Loose ? 23 : 36) | lean.Step(dt / n, 260, Loose ? 20 : 31) | skew.Step(dt / n, 260, Loose ? 20 : 31) | shine.Step(dt / n, 260, 32) | hop.Step(dt / n, 90, 19);
        if (hop.To > 0 && !hopping()) hop.To = 0; // dies down from wherever it is
        beat += dt * Math.PI * 2 / .8; double rise = hop.X * (1 - Math.Cos(beat)) / 2, speed = hop.X * Math.Sin(beat) * 9;
        double stretch = Math.Max(-.25, Math.Min(.25, (lift.V + speed) * .0007)); // stretch on the way up, squash on landing
        st.ScaleX = Math.Max(.2, size.X * (1 - stretch)); st.ScaleY = Math.Max(.2, size.X * (1 + stretch));
        rt.Angle = lean.X; kt.AngleX = skew.X; tt.Y = up * (Math.Max(-3, lift.X) + rise);
        glow.Opacity = Goo.Clamp(shine.X);
        return busy || hop.To > 0;
    }
    // A lone icon (menu tile): reacts only to its own mouse.
    public static void Hover(FrameworkElement zone, Pop p, double grow)
    {
        zone.MouseMove += delegate(object o, MouseEventArgs e) { p.Aim(1, Math.Max(-1, Math.Min(1, e.GetPosition(zone).X / zone.ActualWidth * 2 - 1)), grow); };
        zone.MouseLeave += delegate { p.Aim(0, 0, grow); };
    }
}

// Launch animation: a drop of water leaves the dock and rises. The app's window is kept out of sight
// behind a picture of the screen as it was, until the drop grows and opens onto it. Nothing is done
// to the app's window itself, so a crash here can never leave it hidden.
public class Fx : Window
{
    static Fx current;
    class Bubble { public double X, Y, VX, VY, R, Age, Life; }
    readonly Surface view = new Surface();
    readonly Random rnd = new Random();
    readonly List<Bubble> bubbles = new List<Bubble>();
    readonly ImageSource icon; readonly ImageBrush behind, lens; readonly ScaleTransform zoom = new ScaleTransform(1.22, 1.22);
    readonly Brush body; readonly Pen rim, glow; static readonly Brush shine = Dock.B("#99FFFFFF"), faint = Dock.B("#26FFFFFF"); static readonly Pen bubbleRim = Goo.Ice(new Pen(Dock.B("#B3FFFFFF"), 1.2));
    readonly Spring x, y, a, b, stretch = new Spring(0), wob = new Spring(0), tail = new Spring(1);
    readonly double dpi; readonly Rect work;
    readonly HashSet<IntPtr> before; readonly IntPtr fgBefore;
    readonly Native.WinEvent heard; readonly IntPtr hook1, hook2; // the delegate must stay referenced while hooked
    const double Size = 64, GiveUp = 5;
    readonly string kind; readonly Point start; // kind: Water drop, Zoom, Ripple or Grow
    IntPtr me, thumb; Preview.SIZE full; // Grow: a live picture of the new window, drawn by Windows itself
    double t, dir = -Math.PI / 2, spawn, fade; bool look = true, gone; IntPtr win; Rect target;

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
        if (current != null) current.Close();
        var px = img.PointToScreen(new Point(img.ActualWidth / 2, img.ActualHeight / 2)); var p = from.CompositionTarget.TransformFromDevice.Transform(px); var on = Dock.At(px.X, px.Y).Area;
        double dpi = from.CompositionTarget.TransformToDevice.M11;
        if (over != null) { over.Hide(); Native.DwmFlush(); Native.DwmFlush(); }
        int left = (int)Math.Round(on.X * dpi), top = (int)Math.Round(on.Y * dpi), across = (int)Math.Round(on.Width * dpi), tall = (int)Math.Round(on.Height * dpi); var source = img.Source; double size = img.ActualWidth;
        BitmapSource shot;
        try { shot = await System.Threading.Tasks.Task.Run(() => Glass.Picture(left, top, across, tall)); }
        catch (Exception e) { App.Log(e); return; } // no picture, no animation; the app opens all the same
        if (current != null) current.Close();
        var f = current = new Fx(source, p, size, dpi, shot, style, on);
        f.Show();
        Loop.Run(delegate(double dt) { try { return f.Step(dt); } catch { f.Close(); throw; } }); // must never stay behind on the screen
    }

    Fx(ImageSource s, Point from, double size, double scale, BitmapSource shot, string style, Rect on)
    {
        kind = style; origin = (Vector)on.TopLeft; start = from - origin; // everything in here is measured from the corner of its screen
        // A normal window with a see-through backing: the graphics card composes it. AllowsTransparency
        // would copy the whole screen through the CPU on every frame.
        WindowStyle = WindowStyle.None; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; IsHitTestVisible = false; Title = "Electron launch";
        Left = on.X; Top = on.Y; Width = on.Width; Height = on.Height;
        icon = s; dpi = scale; var wa = System.Windows.Forms.Screen.GetWorkingArea(new System.Drawing.Point((int)((on.X + on.Width / 2) * dpi), (int)((on.Y + on.Height / 2) * dpi))); work = new Rect(wa.X / dpi - on.X, wa.Y / dpi - on.Y, wa.Width / dpi, wa.Height / dpi);
        x = new Spring(start.X) { To = Width / 2 + (start.X - Width / 2) * .12 }; y = new Spring(start.Y) { To = Height * .46 };
        a = new Spring(size * .55) { To = Size }; b = new Spring(size * .55) { To = Size };
        if (kind == "Water drop") wob.V = .9;
        else { x.To = start.X; y.To = start.Y + (kind == "Ripple" ? 0 : start.Y > Height / 2 ? -70 : 70); a.To = b.To = kind == "Ripple" ? size * .8 : 34; }
        rest = a.To;
        var c = Colour(s as BitmapSource);
        var full = new Rect(0, 0, Width, Height);
        behind = new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = full };
        lens = new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = full, Transform = zoom };
        Func<byte, Color> tone = al => Color.FromArgb(al, c.R, c.G, c.B);
        body = Goo.Ice(new RadialGradientBrush(new GradientStopCollection { new GradientStop(tone(40), 0), new GradientStop(tone(70), .6), new GradientStop(tone(165), 1) }) { GradientOrigin = new Point(.38, .3) });
        rim = Goo.Ice(new Pen(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), new GradientStop(tone(110), .5), new GradientStop(Color.FromArgb(220, 255, 255, 255), 1) }, 60), 2.4));
        glow = Goo.Ice(new Pen(new SolidColorBrush(tone(60)), 12));
        before = new HashSet<IntPtr>(Native.Windows().Select(w => w.H)); fgBefore = Native.GetForegroundWindow();
        Content = view;
        SourceInitialized += delegate
        {
            var h = me = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            Native.SeeThrough(h, true);
        };
        heard = delegate(IntPtr k, uint e, IntPtr h, int obj, int child, uint th, uint tm) { if (obj == 0) look = true; };
        hook1 = Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, heard, 0, 0, 2); // a window appeared (not our own)
        hook2 = Native.SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2); // another window came to the front
        Closed += delegate
        {
            gone = true; if (thumb != IntPtr.Zero) Preview.DwmUnregisterThumbnail(thumb); Native.UnhookWinEvent(hook1); Native.UnhookWinEvent(hook2);
            behind.ImageSource = lens.ImageSource = null; Content = null;
            if (current == this) current = null;
        };
    }

    // The first use compiles all of this, which would show as a hitch; done once, unseen, at startup.
    public static void Warm()
    {
        var dot = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgr32, null, new byte[16 * 16 * 4], 64);
        var f = new Fx(dot, new Point(100, 100), 30, 1, dot, "Water drop", new Rect(0, 0, 800, 600));
        for (int i = 0; i < 3; i++) f.Step(.016);
        f.win = Native.FindWindow("Progman", null); f.t = 1; f.Step(.016);
        f.Close();
        f = new Fx(dot, new Point(100, 100), 30, 1, dot, "Grow", new Rect(0, 0, 800, 600)); f.Step(.016); f.win = Native.FindWindow("Progman", null); f.t = 1; f.Step(.016); f.Close();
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
        if (win == IntPtr.Zero && look) { look = false; Look(); }
        Native.RECT r;
        if (win != IntPtr.Zero && (kind == "Grow" ? Native.Frame(win, out r) : Native.GetWindowRect(win, out r)) && r.R - r.L > 60 && !Native.IsIconic(win)) target = new Rect(r.L / dpi - origin.X, r.T / dpi - origin.Y, (r.R - r.L) / dpi, (r.B - r.T) / dpi); // follows a window that is still settling
        if (win != IntPtr.Zero && !new Rect(0, 0, Width, Height).Contains(target.X + target.Width / 2, target.Y + target.Height / 2)) { win = IntPtr.Zero; t = Math.Max(t, GiveUp + .01); } // it opened on another screen

        bool drop = kind == "Water drop", grow = kind == "Grow", open = win != IntPtr.Zero && t > (drop ? .24 : .1), give = win == IntPtr.Zero && t > GiveUp;
        if (open)
        {
            if (a.To == rest) { if (drop) wob.V += 1.1; Blow(x.X, y.X, a.X, b.X, 12, 220); }
            if (kind == "Ripple") a.To = b.To = 1.06 * new[] { target.TopLeft, target.TopRight, target.BottomLeft, target.BottomRight }.Max(c => (c - start).Length);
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
            if (grow && open) { x.Step(h, 230, 30.5); y.Step(h, 230, 30.5); a.Step(h, 230, 30.5); b.Step(h, 230, 30.5); continue; } // all alike and without a bounce: one even movement
            x.Step(h, open ? 120 : 75, open ? 22 : 16); y.Step(h, open ? 120 : 75, open ? 22 : 16);
            a.Step(h, open ? 115 : 130, open ? 21 : 20); b.Step(h, open ? drop ? 88 : 115 : 130, open ? drop ? 18.5 : 21 : 20); // a drop is wide first, as poured water is
            stretch.Step(h, 220, 24); wob.Step(h, 150, 8); tail.Step(h, 80, 16);
        }
        double speed = Math.Sqrt(x.V * x.V + y.V * y.V), g = open ? Goo.Clamp((a.X - rest) / Math.Max(1, a.To - rest)) : 0, g2 = open ? Goo.Clamp((b.X - rest) / Math.Max(1, b.To - rest)) : 0;
        if (speed > 60) dir = Math.Atan2(y.V, x.V);
        stretch.To = open || !drop ? 0 : Math.Min(.16, speed * .00013); tail.To = open || !drop ? 0 : Math.Min(.6, speed * .00045);
        if (!open && !give && (spawn -= dt) < 0) { spawn = speed > 300 ? .022 : .16; Blow(x.X - Math.Cos(dir) * a.X, y.X - Math.Sin(dir) * a.X, 16, 16, 1, 40); }
        if (grow && open) { Live(g); if (Math.Min(g, g2) > .9985) fade = 1; } // it now lies exactly on the real window
        else if (open && Math.Min(g, g2) > .92) fade += dt / .12;
        if (fade >= 1 || t > GiveUp + 3 || (give && a.X < 2 && bubbles.Count == 0)) { Close(); return false; }

        foreach (var q in bubbles.ToArray())
        {
            q.Age += dt; if (q.Age > q.Life) { bubbles.Remove(q); continue; }
            q.VX *= 1 - 3 * dt; q.VY = q.VY * (1 - 2 * dt) - 260 * dt; q.X += (q.VX + Math.Sin(q.Age * 11 + q.R) * 22) * dt; q.Y += q.VY * dt; // up, like air in water
        }
        view.Paint(dc => Draw(dc, g, g2));
        return true;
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
        if (kind == "Grow") { DrawGrow(dc, g); return; }
        double m = Math.Min(g, g2), calm = kind == "Water drop" ? 1 - .72 * m : 0, square = kind == "Zoom" ? 4.5 + 8.5 * m : kind == "Ripple" ? 2 : 2 + 11 * m * m, s2 = stretch.X, s3 = wob.X * .16, tl = tail.X;
        var c = new Point(x.X, y.X);
        var drop = Goo.Blob(c, a.X, b.X, square, delegate(double k)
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
        if (water > .01)
        {
            zoom.CenterX = c.X; zoom.CenterY = c.Y;
            dc.PushOpacity(water);
            dc.DrawGeometry(lens, null, drop); dc.DrawGeometry(body, null, drop);
            double p = a.X * .74 * (1 + wob.X * .1);
            dc.DrawImage(icon, new Rect(c.X - p / 2, c.Y - p / 2 + Math.Sin(t * 3.2) * 2, p, p));
            dc.PushTransform(new RotateTransform(-32, c.X, c.Y));
            dc.DrawEllipse(shine, null, new Point(c.X, c.Y - b.X * .72), a.X * .34, b.X * .085);
            dc.DrawEllipse(faint, null, new Point(c.X, c.Y + b.X * .76), a.X * .4, b.X * .07);
            dc.Pop(); dc.Pop();
        }
        dc.PushOpacity(1 - Goo.Smooth((m - .55) / .45));
        dc.DrawGeometry(null, glow, drop); dc.DrawGeometry(null, rim, drop);
        dc.Pop();
        foreach (var q in bubbles)
        {
            double k = 1 - q.Age / q.Life, r = q.R * Math.Min(1, q.Age * 14 + .2);
            dc.PushOpacity(k); dc.DrawEllipse(faint, bubbleRim, new Point(q.X, q.Y), r, r); dc.Pop();
        }
        dc.Pop();
    }

    void Look() // has the app shown a window yet?
    {
        IntPtr h = Native.GetForegroundWindow();
        var fresh = Native.Windows().FirstOrDefault(w => !before.Contains(w.H));
        if (fresh != null) h = fresh.H; // also right for apps that only wake up a window they already had
        else if (h == fgBefore || !before.Contains(h)) return;
        Native.RECT r;
        if (!Native.IsIconic(h) && Native.GetWindowRect(h, out r) && r.R - r.L > 60 && r.B - r.T > 60) win = h;
    }
}