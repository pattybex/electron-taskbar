using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

// One frame loop for every animation; it only runs while something is moving.
public static class Loop
{
    static readonly List<Func<double, bool>> all = new List<Func<double, bool>>();
    static double last;
    // Windows wakes programs every 15 ms unless asked for better, which makes frames uneven. Only asked for while something moves.
    [System.Runtime.InteropServices.DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm")] static extern uint timeEndPeriod(uint ms);
    public static void Run(Func<double, bool> step) // step(seconds) returns false when it has come to rest
    {
        if (all.Contains(step)) return;
        if (all.Count == 0) { last = -1; timeBeginPeriod(1); CompositionTarget.Rendering += Frame; }
        all.Add(step);
    }
    public static bool Runs(Func<double, bool> step) { return all.Contains(step); }
    static void Frame(object o, EventArgs e)
    {
        double now = ((RenderingEventArgs)e).RenderingTime.TotalSeconds, dt = last < 0 ? .008 : now - last; // when this frame is shown, so movement is even
        if (dt <= 0) return; // WPF can raise the event twice for one frame
        last = now;
        foreach (var s in all.ToArray())
        {
            bool more = false;
            try { more = s(Math.Min(.034, dt)); } // a late frame slows things for a moment instead of making them jump
            catch (Exception ex) { App.Log(ex); }
            if (!more) all.Remove(s);
        }
        if (all.Count == 0) { CompositionTarget.Rendering -= Frame; timeEndPeriod(1); }
    }
    public static int Steps(double dt) { return Math.Max(1, (int)Math.Ceiling(dt / .004)); } // small steps keep springs stable at any frame rate
}

// A drop that runs to what the mouse is on: the side in front leads, the rest is pulled along, and it gets thinner as it is drawn out.
public class Glide : Surface
{
    readonly Spring left = new Spring(0), top = new Spring(0), right = new Spring(0), bottom = new Spring(0), show = new Spring(0); readonly double round; readonly Brush fill, sheen; readonly Pen rim; bool ahead, below;
    public Glide(double radius, Brush colour) // no colour: clear glass
    {
        round = radius; bool dark = ((SolidColorBrush)Application.Current.Resources["TextBrush"]).Color.R < 128; // dark words: the white style
        Func<byte, byte, Brush> down = (a, b) => { byte c = (byte)(dark ? 0 : 255); return Goo.Ice(new LinearGradientBrush(Color.FromArgb(a, c, c, c), Color.FromArgb(b, c, c, c), 90)); };
        fill = colour ?? down(dark ? (byte)22 : (byte)44, dark ? (byte)30 : (byte)20); sheen = colour == null ? null : Goo.Ice(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(34, 0, 0, 0), 90)); rim = colour != null ? null : Goo.Ice(new Pen(down(dark ? (byte)26 : (byte)120, dark ? (byte)40 : (byte)26), 1));
    }
    public void To(FrameworkElement at, Point? mouse = null) // null: away
    {
        if (at == null) { show.To = 0; Loop.Run(Step); return; }
        var p = at.TranslatePoint(new Point(), this); double w = at.ActualWidth, h = at.ActualHeight; if (w < 1) return;
        if (mouse != null) { p.X += (mouse.Value.X / w - .5) * 5; p.Y += (mouse.Value.Y / h - .5) * 5; } // it leans a little towards the mouse
        if (Math.Abs(p.X - left.To) > w * .3) ahead = p.X > left.To; if (Math.Abs(p.Y - top.To) > h * .3) below = p.Y > top.To;
        left.To = p.X; top.To = p.Y; right.To = p.X + w; bottom.To = p.Y + h; show.To = 1;
        if (show.X < .04 || !SystemParameters.ClientAreaAnimation) foreach (var s in new[] { left, top, right, bottom }) { s.X = s.To; s.V = 0; }
        Loop.Run(Step);
    }
    bool Step(double dt)
    {
        bool busy = false; Action<Spring, double, bool> go = (s, h, lead) => busy |= s.Step(h, lead ? 620 : 260, lead ? 40 : 27);
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) { double h = dt / n; go(left, h, !ahead); go(right, h, ahead); go(top, h, !below); go(bottom, h, below); busy |= show.Step(h, 420, 38); }
        double w = right.X - left.X, tall = bottom.X - top.X, w0 = right.To - left.To, h0 = bottom.To - top.To, thin = Math.Min(.3, Math.Max(0, w / Math.Max(1, w0) - 1) * .16), slim = Math.Min(.3, Math.Max(0, tall / Math.Max(1, h0) - 1) * .16);
        var r = new Rect(left.X + w * slim / 2, top.X + tall * thin / 2, Math.Max(1, w * (1 - slim)), Math.Max(1, tall * (1 - thin))); double k = Goo.Clamp(show.X), less = .1 * (1 - k); r.Inflate(-r.Width * less / 2, -r.Height * less / 2);
        double c = Math.Min(round * (1 + 2 * Math.Max(thin, slim)), Math.Min(r.Width, r.Height) / 2);
        Paint(dc => { if (k < .01) return; dc.PushOpacity(k); dc.DrawRoundedRectangle(fill, rim, r, c, c); if (sheen != null) dc.DrawRoundedRectangle(sheen, null, r, c, c); dc.Pop(); });
        return busy;
    }
}

// Every list glides after the mouse wheel instead of jumping a few lines at a time.
public static class Wheel
{
    static ScrollViewer on; static double put; static readonly Spring y = new Spring(0);
    public static void Smooth() { EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(Turn)); }
    static void Turn(object o, MouseWheelEventArgs e)
    {
        var v = (ScrollViewer)o; if (e.Handled || v.ScrollableHeight <= 0 || !SystemParameters.ClientAreaAnimation) return;
        e.Handled = true;
        if (on != v) { Stop(); on = v; y.X = y.To = put = v.VerticalOffset; y.V = 0; }
        if (v.Background == null) v.Background = Brushes.Transparent; // still feels the wheel while its content does not
        int lines = SystemParameters.WheelScrollLines; if (lines < 0) lines = 9; // a page at a time
        y.To = Math.Max(0, Math.Min(v.ScrollableHeight, y.To - e.Delta / 120.0 * lines * 36));
        Loop.Run(Step);
    }
    static void Touch(bool yes) { var c = on.Content as UIElement; if (c != null) c.IsHitTestVisible = yes; }
    static void Stop() { if (on != null) Touch(true); on = null; }
    static bool Step(double dt)
    {
        if (on == null) return false;
        if (Math.Abs(on.VerticalOffset - put) > 1.5 || !on.IsVisible) { Stop(); return false; } // moved by something else, such as the scroll bar
        bool busy = false; y.To = Math.Min(y.To, on.ScrollableHeight);
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = y.Step(dt / n, 240, 31);
        Touch(Math.Abs(y.V) < 260); // what rushes past under the mouse should not light up
        on.ScrollToVerticalOffset(put = Math.Max(0, Math.Min(on.ScrollableHeight, y.X)));
        if (busy && Math.Abs(y.To - y.X) > .3) return true;
        on.ScrollToVerticalOffset(y.To); Stop(); return false;
    }
}

// Menus and tips grow out of whatever the mouse is on and fade away again; the content of a window rises into place.
public static class Entrance
{
    static bool On { get { return SystemParameters.ClientAreaAnimation; } }
    public static void Setup()
    {
        foreach (var k in new[] { SystemParameters.MenuPopupAnimationKey, SystemParameters.ToolTipPopupAnimationKey }) Application.Current.Resources[k] = On ? PopupAnimation.Fade : PopupAnimation.None;
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(Grow)); EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(Grow));
    }
    static void Grow(object o, RoutedEventArgs e)
    {
        var c = (Control)o; if (!On || VisualTreeHelper.GetChildrenCount(c) == 0) return;
        var b = (FrameworkElement)VisualTreeHelper.GetChild(c, 0); var size = new ScaleTransform(); var k = new Spring(o is ToolTip ? .86 : .72) { To = 1 }; bool set = false;
        size.ScaleX = size.ScaleY = k.X; b.RenderTransform = size; b.RenderTransformOrigin = new Point(.5, 1);
        Loop.Run(delegate(double dt)
        {
            if (!set && b.ActualWidth > 0) { set = true; var p = Mouse.GetPosition(b); b.RenderTransformOrigin = new Point(Goo.Clamp(p.X / b.ActualWidth), Goo.Clamp(p.Y / b.ActualHeight)); }
            bool busy = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = k.Step(dt / n, 620, 48);
            size.ScaleX = size.ScaleY = k.X; if (!busy) b.RenderTransform = null; return busy;
        });
    }
    public static void Rise(Window w)
    {
        var c = (FrameworkElement)w.Content; if (!On) return;
        var up = new TranslateTransform(0, 30); var k = new Spring(1) { To = 0 }; c.RenderTransform = up; c.Opacity = 0;
        w.ContentRendered += delegate
        {
            c.CacheMode = Goo.Ice(new BitmapCache(PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice.M11)); // one picture while it moves
            Loop.Run(delegate(double dt)
            {
                bool busy = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = k.Step(dt / n, 240, 30);
                up.Y = 30 * k.X; c.Opacity = 1 - Goo.Clamp(k.X); if (!busy) { c.CacheMode = null; c.RenderTransform = null; } return busy;
            });
        };
    }
}

// Draws straight into one visual, so a new frame costs no layout pass.
public class Surface : FrameworkElement
{
    readonly DrawingVisual v = new DrawingVisual();
    public Surface() { AddVisualChild(v); IsHitTestVisible = false; }
    protected override int VisualChildrenCount { get { return 1; } }
    protected override Visual GetVisualChild(int i) { return v; }
    public void Dye(Lens e) { var was = v.Effect as Lens; if (was == e) return; v.Effect = e; if (was != null) was.Free(); }
    public void Paint(Action<DrawingContext> draw) { using (var dc = v.RenderOpen()) draw(dc); }
}

// A line of water: neighbouring points pull on each other, so a push travels outwards as a wave.
public class Ripple
{
    public readonly double[] H, V, To;
    readonly double[] aim; readonly double stiff, pull, damp; readonly bool ring; // aim glides to To, as in Spring
    public Ripple(int n, double stiffness, double tension, double damping, bool closed = false) { ring = closed; H = new double[n]; V = new double[n]; To = new double[n]; aim = new double[n]; stiff = stiffness; pull = tension; damp = damping; }
    public bool Step(double dt)
    {
        int n = H.Length; bool busy = false;
        for (int i = 0; i < n; i++) aim[i] += (To[i] - aim[i]) * Math.Min(1, 45 * dt);
        for (int i = 0; i < n; i++)
        {
            double push = (aim[i] - H[i]) * stiff + (H[i > 0 ? i - 1 : ring ? n - 1 : 0] + H[i < n - 1 ? i + 1 : ring ? 0 : i] - 2 * H[i]) * pull;
            V[i] += (push - V[i] * damp) * dt; busy |= Math.Abs(push) > .06 * stiff || Math.Abs(To[i] - aim[i]) > .05; // still when nothing pulls at it, also while it is being held up
        }
        for (int i = 0; i < n; i++) { H[i] += V[i] * dt; busy |= Math.Abs(V[i]) > .5; }
        return busy;
    }
    public void Keep(Ripple o) { int m = o.H.Length; for (int i = 0; i < H.Length; i++) { int j = i * m / H.Length; H[i] = o.H[j]; V[i] = o.V[j]; To[i] = o.To[j]; aim[i] = o.aim[j]; } } // goes on moving with another number of points
    public double At(double u) // u is 0..1 along the line
    {
        double p = Math.Max(0, Math.Min(1, u)) * (H.Length - 1); int i = Math.Min(H.Length - 2, (int)p);
        return H[i] + (H[i + 1] - H[i]) * (p - i);
    }
    public double Round(double u) // a closed ring, smooth between the points
    {
        int n = H.Length; double p = u * n; int i = (int)p; p -= i; double a = H[(i + n - 1) % n], b = H[i % n], c = H[(i + 1) % n], d = H[(i + 2) % n];
        return b + p * (c - a + p * (2 * a - 5 * b + 4 * c - d + p * (3 * (b - c) + d - a))) / 2;
    }
    public void Aim(double u, double width, double height) { for (int i = 0; i < To.Length; i++) { double d = (i / (To.Length - 1.0) - u) / width; To[i] = height * Math.Exp(-d * d / 2); } }
    public void Hit(double u, double width, double speed) { for (int i = 0; i < V.Length; i++) { double d = (i / (V.Length - 1.0) - u) / width; V[i] += speed * Math.Exp(-d * d / 2); } }
}

public static class Goo
{
    public static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
    public static double Smooth(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }
    public static T Ice<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public static void Curve(StreamGeometryContext g, Point[] p, bool closed) // smooth line through the points, starting at p[0]
    {
        int n = p.Length;
        for (int i = 0; i < (closed ? n : n - 1); i++)
        {
            Point a = closed ? p[(i + n - 1) % n] : p[Math.Max(0, i - 1)], b = p[i], c = p[(i + 1) % n], d = closed ? p[(i + 2) % n] : p[Math.Min(n - 1, i + 2)];
            g.BezierTo(b + (c - a) / 6, c - (d - b) / 6, c, true, true);
        }
    }
    // n = 2 is an ellipse, higher values get closer to a rectangle; bend(angle) pushes the edge in or out.
    public static StreamGeometry Blob(Point c, double a, double b, double n, Func<double, double> bend, int count = 72)
    {
        a = Math.Max(.5, a); b = Math.Max(.5, b);
        var p = new Point[count];
        for (int i = 0; i < count; i++)
        {
            double t = i * Math.PI * 2 / count, x = Math.Cos(t), y = Math.Sin(t);
            double r = Math.Pow(Math.Pow(Math.Abs(x) / a, n) + Math.Pow(Math.Abs(y) / b, n), -1 / n) * (1 + bend(t));
            p[i] = new Point(c.X + x * r, c.Y + y * r);
        }
        var s = new StreamGeometry();
        using (var g = s.Open()) { g.BeginFigure(p[0], true, true); Curve(g, p, true); }
        s.Freeze();
        return s;
    }
}

// The body of the dock. Its outline is one closed ring of water: top, ends and corners all give way to the mouse.
public class LiquidBar : Surface
{
    public Brush Fill, Tint, Edge; public double Radius, Pad = 48; public bool Down, Loose, Light, Metal; // Pad: how far the water can rise
    public Pane Glass; public Rect Back; Rect drawn; double shine, over; Matrix now = Matrix.Identity; // Back: where the picture behind it lies in the window
    public double Wide { get { return wide.X; } }
    public double Flowed; double pace; // liquid metal: how far it has flowed, and how fast it does
    readonly Spring wide = new Spring(0); // follows the real width, so the bar stretches when something is added
    Ripple w; Point[] at; Vector[] side; double[] reach;
    static readonly Pen inner = Goo.Ice(new Pen(Goo.Ice(new SolidColorBrush(Color.FromArgb(22, 255, 255, 255))), 5));

    protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); wide.To = ActualWidth; if (w == null || !IsVisible || !SystemParameters.ClientAreaAnimation) { wide.X = wide.To; wide.V = 0; } else Loop.Run(Step); Lay(); }
    public void Lay()
    {
        double W = wide.X, left = (ActualWidth - W) / 2, H = ActualHeight, r = Math.Max(5, Math.Min(Radius, H / 2)), a = W - 2 * r, b = H - 2 * r, arc = r * Math.PI / 2, all = 2 * a + 2 * b + 4 * arc;
        if (a < 20) { w = null; return; }
        int n = (int)(all / 7); var old = w;
        w = new Ripple(n, 260, 420, Loose ? 12 : 25, true); at = new Point[n]; side = new Vector[n]; reach = new double[n];
        if (old != null) w.Keep(old);
        for (int i = 0; i < n; i++)
        {
            double s = all * i / n; int part = 0; // clockwise from the top left: edge, corner, edge, corner...
            foreach (var len in new[] { a, arc, b, arc, a, arc, b, arc }) { if (s < len || part == 7) break; s -= len; part++; }
            double t = part % 2 == 1 ? s / r : 0, x, y; int q = part / 2; Vector o; // o: outwards, for the top edge or the top right corner
            if (part % 2 == 1) o = new Vector(Math.Sin(t), -Math.Cos(t)); else o = new Vector(0, -1);
            for (int k = 0; k < q; k++) o = new Vector(-o.Y, o.X);
            if (part % 2 == 0) { x = q == 0 ? r + s : q == 1 ? W : q == 2 ? W - r - s : 0; y = q == 0 ? 0 : q == 1 ? r + s : q == 2 ? H : H - r - s; }
            else { x = (q < 2 ? W - r : r) + o.X * r; y = (q == 1 || q == 2 ? H - r : r) + o.Y * r; }
            double up = 1 - Goo.Smooth(Goo.Clamp((Down ? H - y : y) / H)); // 1 at the free side, 0 at the screen edge
            at[i] = new Point(left + x, y); side[i] = o; reach[i] = .08 + .92 * up;
        }
        for (int k = 0; k < 4; k++) { var was = (Vector[])side.Clone(); for (int i = 0; i < n; i++) side[i] = (was[(i + n - 1) % n] + was[i] * 2 + was[(i + 1) % n]) / 4; } // straight edges flow into the corners
        Draw();
    }
    double Near(int i, double x, double width) { double dx = at[i].X - x, dy = (Down ? ActualHeight - at[i].Y : at[i].Y) * .6; return reach[i] * Math.Exp(-(dx * dx + dy * dy) / (2 * width * width)); }
    public void Aim(double x, double width, double height) { shine = height > 0 ? 1 : 0; if (height > 0) over = x; mouse = new Point3D(x, width, height); Pull(); }
    public void Hold(double x, double width, double height) { var h = new Point3D(x, width, height); if (h != held) { held = h; Pull(); } } // up to the preview, for as long as it is out
    Point3D mouse, held; public event Action Moved; // where the water is drawn to: middle, width, height
    void Pull() { if (w == null) return; for (int i = 0; i < at.Length; i++) w.To[i] = Math.Max(mouse.Z == 0 ? 0 : mouse.Z * Near(i, mouse.X, mouse.Y), held.Z == 0 ? 0 : held.Z * Near(i, held.X, held.Y)); Loop.Run(Step); }
    void Stir(double speed) { pace = Math.Min(4, pace + Math.Abs(speed) / 200); Loop.Run(Step); }
    public double Rise(double x) // how far the water stands out at x, on the free side
    {
        double sum = 0, all = 0; if (w != null) for (int i = 0; i < at.Length; i++) { double k = reach[i] < .5 ? 0 : 7.5 - Math.Abs(at[i].X - x); if (k > 0) { sum += w.H[i] * k; all += k; } }
        return all == 0 ? 0 : sum / all;
    }
    double tieX, tieHalf, tied; public void Tie(double x, double half, double much) { if (tieX == x && tieHalf == half && tied == much) return; tieX = x; tieHalf = half; tied = much; if (Glass != null) Join(); } // where the preview's neck comes out of it
    void Join() { Glass.SetValue(Pane.Neck, new Point4D(tieX - (ActualWidth - wide.X) / 2, Math.Max(1, tieHalf), tied, Down ? -1 : 1)); }
    public double Murk = .5; public bool Own; // how blurred the middle is; Own: the picture belongs to the bar and moves with it
    public void Splash(double x, double speed) { if (w == null) return; for (int i = 0; i < at.Length; i++) w.V[i] += speed * Near(i, x, 16); Stir(speed); }
    public void Slosh(double speed) { if (w == null) return; for (int i = 0; i < at.Length; i++) w.V[i] += speed * reach[i] * Math.Cos(at[i].X / Math.Max(1, ActualWidth) * 6 * Math.PI); Stir(speed); } // all of it, as when a bowl is put down
    bool Step(double dt)
    {
        if (w == null) return false;
        bool busy = false, stretch = wide.X != wide.To, warm = Math.Abs(shine - glow) > .004; glow = warm ? glow + (shine - glow) * Math.Min(1, dt * 9) : shine;
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = w.Step(dt / n) | (stretch && wide.Step(dt / n, 300, 33));
        double go = Metal && busy && SystemParameters.ClientAreaAnimation ? 1 : 0; pace = go == 0 && pace < .02 || !Metal ? 0 : pace + (go - pace) * (1 - Math.Exp(-dt * (go > pace ? 8 : 1.7))); Flowed = (Flowed + 1.2 * pace * dt) % Pane.Lap; // heavy: it is slow to come to rest
        if (stretch) { Lay(); return true; }
        Draw(); if (Moved != null) Moved();
        return busy || warm || pace > 0;
    }
    public void Draw()
    {
        if (w == null) return;
        if (Pane.Works) { Pour(); return; }
        if (Glass != null) { Glass = null; Dye(null); }
        var p = new Point[at.Length];
        for (int i = 0; i < p.Length; i++) p[i] = at[i] + side[i] * w.H[i];
        var s = new StreamGeometry();
        using (var g = s.Open()) { g.BeginFigure(p[0], true, true); Goo.Curve(g, p, true); }
        s.Freeze();
        var pen = Goo.Ice(new Pen(Edge, 1.2));
        Paint(delegate(DrawingContext dc) { if (Fill != null) dc.DrawGeometry(Fill, null, s); dc.DrawGeometry(Tint, inner, s); dc.DrawGeometry(null, pen, s); });
    }
    double glow, dim = 1; // light that follows the mouse; how much light passes
    void Pour() // the same outline and colours, for the graphics card
    {
        if (Glass == null) { Glass = new Pane(); drawn = Rect.Empty; Dye(Glass); }
        Glass.Cast(Metal); double W = wide.X, H = ActualHeight; var area = new Rect((ActualWidth - W) / 2 - Pad, -Pad, W + 2 * Pad, H + 2 * Pad);
        if (area != drawn) { drawn = area; Paint(dc => dc.DrawRectangle(faint, null, area)); Glass.SetValue(Pane.Size, new Point4D(area.Width, area.Height, W, H)); Settle(now); }
        Glass.Outline(w, Pane.Range(Pad)); Join();
        Glass.SetValue(Pane.Look, new Point4D(dim, Metal ? Flowed : Light ? 1 : 0, over - area.X - Pad, glow));
    }
    public void Dress(double pixels, double light) // after a change of style, size or background
    {
        dim = light; if (Glass == null) return;
        var c = ((SolidColorBrush)Tint).Color; Glass.SetValue(Pane.Tint, new Point4D(c.R / 255.0, c.G / 255.0, c.B / 255.0, c.A / 255.0));
        Glass.SetValue(Pane.Shape, new Point4D(Pad, Math.Max(5, Math.Min(Radius, ActualHeight / 2)), pixels, Pane.Range(Pad))); Glass.SetValue(Pane.Own, new Point4D(Murk, 0, 0, 0)); Settle(now); Draw();
    }
    public void Settle(Matrix m) // m: from here to the window. What lies behind stays where it is while the glass moves
    {
        now = m; if (Glass == null || Back.Width <= 0 || drawn.IsEmpty) return; double x = drawn.X + Pad; if (Own) m = Matrix.Identity;
        Glass.SetValue(Pane.Map, new Point4D(m.M11 / Back.Width, m.M22 / Back.Height, (m.OffsetX + x * m.M11 - Back.X) / Back.Width, (m.OffsetY - Back.Y) / Back.Height));
    }
    static readonly Brush faint = Goo.Ice(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))); // should the shader ever not run, there is nothing to see
}
