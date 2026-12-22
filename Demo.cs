using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// A small picture of an animation, in the settings. It plays when you point at it or choose it.
public class Demo : Surface
{
    readonly string set, kind; double t = Rest; const double Rest = .5, W = 112, H = 66;
    static readonly Pen ring = Goo.Ice(new Pen(Dock.B("#FFFFFFFF"), 1.6)), halo = Goo.Ice(new Pen(Dock.B("#4478A8FF"), 6)), edge = Goo.Ice(new Pen(Dock.B("#F2F4F4F6"), 3) { LineJoin = PenLineJoin.Round }), hot = Goo.Ice(new Pen(Dock.B("#FFFFFFFF"), 1.3)), tube = Goo.Ice(new Pen(Dock.B("#7078A8FF"), 4.5));
    static readonly Brush desk = Dock.B("#22FFFFFF"), bar = Dock.B("#66FFFFFF"), icon = Dock.B("#CCFFFFFF"), win = Dock.B("#F2F4F4F6"), line = Dock.B("#33000000"), steel = Dock.Steel(1), shard = Dock.B("#C8586070"); static readonly Pen fire = Goo.Ice(new Pen(Dock.B("#FFFFC070"), 1.7)), heat = Goo.Ice(new Pen(Dock.B("#70FF5A14"), 6));
    public Demo(string which, string name) { set = which; kind = name; Width = W; Height = H; Draw(); }
    public void Play() { if (kind != "Off" && SystemParameters.ClientAreaAnimation) Loop.Run(Step); }
    bool Step(double dt) // from the middle, round once, and back to the middle
    {
        double was = t; t += dt / 1.1; bool end = was < Rest && t >= Rest; if (t > 1.15) t = 0; if (end) t = Rest;
        Draw(); return !end;
    }
    static double Mix(double a, double b, double k) { return a + (b - a) * k; }
    static double Swing(double p) { return p <= 0 ? 0 : 1 - Math.Exp(-6 * p) * Math.Cos(11 * p); } // past its place and back
    static Rect Around(double x, double y, double w, double h) { return new Rect(x - Math.Max(0, w) / 2, y - Math.Max(0, h) / 2, Math.Max(0, w), Math.Max(0, h)); }
    void Draw() { Paint(delegate(DrawingContext dc) { dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), 7, 7)); dc.DrawRectangle(desk, null, new Rect(0, 0, W, H)); if (set == "Launch") Launch(dc); else if (set == "Switch") Switch(dc); else if (set == "Panel") Panel(dc); else Hover(dc); dc.Pop(); }); }
    void Bar(DrawingContext dc) { dc.DrawRoundedRectangle(bar, null, Around(W / 2, H - 9, 64, 11), 4, 4); }
    void Dots(DrawingContext dc, bool middle) { for (int i = -1; i < 2; i++) if (i != 0 || middle) dc.DrawRoundedRectangle(icon, null, Around(W / 2 + i * 15, H - 9, 6, 6), 2, 2); }
    void Window(DrawingContext dc, Rect r, double round, double o)
    {
        if (o <= 0 || r.Width < 1 || r.Height < 1) return;
        dc.PushOpacity(Goo.Clamp(o)); dc.DrawRoundedRectangle(win, null, r, round, round);
        if (r.Width > 30 && r.Height > 14) dc.DrawRectangle(line, null, new Rect(r.X + 6, r.Y + 6, r.Width * .4, 2));
        dc.Pop();
    }
    void Launch(DrawingContext dc)
    {
        Bar(dc); Dots(dc, true); double p = Goo.Clamp(t), up = Goo.Smooth(p / .4), o = Goo.Smooth((p - .36) / .4), y = Mix(H - 9, 27, up); var full = Around(W / 2, 26, 74, 38);
        if (kind == "Off") Window(dc, full, 4, 1);
        else if (kind == "Water drop" || kind == "Liquid metal") { double w = Mix(9 + 4 * up, full.Width, o), h = Mix(9 + 5 * up, full.Height, Goo.Smooth((p - .42) / .42)); Window(dc, Around(W / 2, Mix(y, 26, o), w, h), Mix(Math.Min(w, h) / 2, 4, o), 1); if (kind == "Liquid metal") { dc.PushOpacity(1 - o * o); dc.DrawRoundedRectangle(steel, null, Around(W / 2, Mix(y, 26, o), w, h), Mix(Math.Min(w, h) / 2, 4, o), Mix(Math.Min(w, h) / 2, 4, o)); dc.Pop(); } }
        else if (kind == "Line") { double u = Goo.Smooth(p / .34), s = Goo.Smooth((p - .36) / .44); if (u > .02) Window(dc, new Rect(W / 2 - Mix(.8, full.Width / 2, s), Mix(H - 15, 7, u), Mix(1.6, full.Width, s), Mix(0, Mix(H - 22, full.Height, s), u)), Mix(.8, 4, s), 1); }
        else if (kind == "Portal")
        {
            double r = Mix(6 * Goo.Smooth(p / .2), 46, Goo.Smooth((p - .34) / .5)), cy = Mix(H - 12, 26, up), left = 1 - Goo.Smooth((p - .74) / .2);
            dc.PushClip(new EllipseGeometry(new Point(W / 2, cy), r, r)); if (o > 0) Window(dc, full, 4, 1); dc.Pop(); if (left <= 0) return; dc.PushOpacity(left); dc.DrawEllipse(null, ring, new Point(W / 2, cy), r, r); dc.DrawEllipse(null, halo, new Point(W / 2, cy), r, r);
            for (int i = 0; i < 9; i++) { double a = i * .7 + p * 9, f = r + 3 + (i * 5 + p * 60) % 11; dc.DrawEllipse(win, null, new Point(W / 2 + f * Math.Cos(a), cy + f * Math.Sin(a)), .9, .9); }
            dc.Pop();
        }
        else if (kind == "Black hole")
        {
            double grow = Goo.Smooth(p / .3), crush = Goo.Smooth((p - .5) / .1), burst = Goo.Smooth((p - .6) / .32), r = Mix(Mix(8 * grow, 2.5, crush), 46, burst), left = 1 - Goo.Smooth((p - .78) / .18); var at = new Point(W / 2, Mix(H - 12, 26, Goo.Smooth(p / .36)));
            if (t == Rest) { r = 9; crush = 0; } if (burst > 0) { dc.PushClip(new EllipseGeometry(at, r, r)); Window(dc, full, 4, 1); dc.Pop(); } if (left <= 0) return;
            dc.PushOpacity(left); if (burst == 0) dc.DrawEllipse(Brushes.Black, null, at, r, r); dc.DrawEllipse(null, halo, at, r, r); dc.DrawEllipse(null, ring, at, r, r);
            if (crush < 1) { double k = 1 - crush; dc.PushTransform(new RotateTransform(-17, at.X, at.Y)); var near = new StreamGeometry(); using (var c = near.Open()) { c.BeginFigure(new Point(at.X - r * 2.6 * k, at.Y), false, false); c.ArcTo(new Point(at.X + r * 2.6 * k, at.Y), new Size(r * 2.6 * k, r * .75 * k), 0, false, SweepDirection.Counterclockwise, true, true); } dc.DrawGeometry(null, tube, near); dc.DrawGeometry(null, ring, near); dc.Pop(); }
            dc.Pop();
        }
        else if (kind == "Burn")
        {
            double r = Mix(6 * Goo.Smooth(p / .2), 60, Goo.Smooth((p - .34) / .56)), cy = Mix(H - 12, 26, up), left = 1 - Goo.Smooth((p - .8) / .2); var g = new StreamGeometry();
            using (var c = g.Open()) for (int i = 0; i < 48; i++) { double a = i * Math.PI / 24, f = r * (1 + .1 * Math.Sin(3 * a + 1) + .08 * Math.Sin(7 * a) + .05 * Math.Sin(13 * a + p * 9)); var q = new Point(W / 2 + f * Math.Cos(a), cy + f * Math.Sin(a)); if (i == 0) c.BeginFigure(q, true, true); else c.LineTo(q, true, true); }
            dc.PushClip(g); if (o > 0) Window(dc, full, 4, 1); dc.Pop(); if (left <= 0) return; dc.PushOpacity(left); dc.DrawGeometry(null, heat, g); dc.DrawGeometry(null, fire, g);
            for (int i = 0; i < 9; i++) { double a = i * .7, f = r + 2, u = (i * .37 + p * 2.4) % 1; dc.DrawEllipse(fire.Brush, null, new Point(W / 2 + f * Math.Cos(a), cy + f * Math.Sin(a) - u * 14), 1.1 * (1 - u), 1.1 * (1 - u)); }
            dc.Pop();
        }
        else if (kind == "Shatter")
        {
            double fly = Goo.Clamp((p - .12) / .24), fall = Goo.Clamp((p - .38) / .6); var c = new Point(W / 2, 26); if (t == Rest) fall = .16;
            if (p >= .38 || t == Rest) Window(dc, full, 4, 1);
            for (int i = 0; i < 12 && (p >= .36 || t == Rest); i++) // a ring of splinters
            {
                double a = i * Math.PI / 6 + .2, b = a + Math.PI / 6, away = fall * 16, y0 = fall * fall * 46; if (fall >= 1) break; var m = new Vector(Math.Cos((a + b) / 2) * away, Math.Sin((a + b) / 2) * away + y0); var g = new StreamGeometry();
                using (var d = g.Open()) { d.BeginFigure(c + m, true, true); d.LineTo(new Point(c.X + 40 * Math.Cos(a), c.Y + 21 * Math.Sin(a)) + m, true, true); d.LineTo(new Point(c.X + 40 * Math.Cos(b), c.Y + 21 * Math.Sin(b)) + m, true, true); }
                dc.PushOpacity(1 - fall); dc.PushTransform(new RotateTransform((i % 2 * 2 - 1) * fall * 50, c.X + m.X, c.Y + m.Y)); dc.DrawGeometry(shard, ring, g); dc.Pop(); dc.Pop();
            }
            if (p < .38 && t != Rest) { double s = Mix(8, 16, fly); dc.DrawRoundedRectangle(win, null, Around(W / 2, Mix(H - 20, 26, fly * fly), s, s), 3, 3); }
        }
        else if (kind == "Genie")
        {
            double rise = 1 - Math.Pow(1 - Goo.Clamp(p / .5), 3), bend = 1 - Goo.Smooth((p - .2) / .45), foot = H - 14, head = Mix(foot, full.Top, rise), low = Math.Min(foot, head + full.Height); if (rise < .01) return;
            Func<double, double> half = v => Mix(full.Width / 2, 3, Goo.Smooth((v - full.Top) / (foot - full.Top)) * bend); var s = new StreamGeometry();
            using (var c = s.Open()) { c.BeginFigure(new Point(W / 2 - half(head), head), true, true); for (int i = 0; i <= 16; i++) { double v = Mix(head, low, i / 16.0); c.LineTo(new Point(W / 2 + half(v), v), true, true); } for (int i = 16; i >= 0; i--) { double v = Mix(head, low, i / 16.0); c.LineTo(new Point(W / 2 - half(v), v), true, true); } }
            dc.DrawGeometry(win, edge, s); if (low - head > 12) dc.DrawRectangle(line, null, new Rect(W / 2 - half(head + 6) + 6, head + 6, half(head + 6) * .8, 2));
        }
        else if (kind == "Zoom") Window(dc, Around(W / 2, Mix(Mix(H - 9, 34, up), 26, o), Mix(10, full.Width, o), Mix(10, full.Height, o)), 4, up);
        else if (kind == "Grow") { double g = 1 - Math.Pow(1 - Goo.Clamp((p - .12) / .7), 3); Window(dc, Around(W / 2, Mix(H - 9, 26, g), Mix(6, full.Width, g), Mix(6, full.Height, g)), Mix(2, 4, g), g * 4); }
        else { double r = Goo.Smooth(p / .85) * 74; dc.PushClip(new EllipseGeometry(new Point(W / 2, H - 9), r, r)); Window(dc, full, 4, 1); dc.Pop(); dc.DrawEllipse(null, new Pen(bar, 1.5), new Point(W / 2, H - 9), r, r); }
    }
    void Switch(DrawingContext dc)
    {
        double p = t == Rest ? .5 : Goo.Clamp((t - .12) / .7), e = 1 - Math.Pow(1 - p, 3), q = t == Rest ? .36 : e; var full = Around(W / 2, 26, 74, 38); var from = new Rect(W / 2 - 13, 34, 26, 14);
        if (kind == "Enlarge" || kind == "Bubble")
        {
            double s = kind == "Bubble" && t != Rest ? Swing(p * 1.2) : q; var r = new Rect(Mix(from.X, full.X, q), Mix(from.Y, full.Y, q), Mix(from.Width, full.Width, s), Mix(from.Height, full.Height, q)); r.X = W / 2 - r.Width / 2; Bar(dc); Dots(dc, true);
            var g = r; g.Inflate(4, 4); dc.PushOpacity(1 - Goo.Smooth((q - .5) / .5)); double c = kind == "Bubble" ? g.Height / 2.2 : 4; if (kind == "Bubble") g.Inflate(5, 1); dc.DrawRoundedRectangle(bar, ring, g, c, c); dc.Pop(); Window(dc, r, 2, 1); return;
        }
        if (kind == "Slide") { full.Y += (1 - q) * 50; Window(dc, full, 4, 1); Bar(dc); Dots(dc, true); return; }
        Window(dc, full, 4, 1); int n = kind == "Doors" ? 2 : kind == "Blinds" ? 7 : 0;
        for (int i = 0; i < n; i++) // panes of the old picture, turning away
        {
            double u = Goo.Smooth(n == 2 ? p : p * 1.7 - i * .1), thin = Math.Cos(u * Math.PI / 2), w = full.Width / n, l = full.X + i * w, low = n == 2 ? 5 * u : 0; if (thin < .03) continue;
            double a = n == 2 ? i == 0 ? l : l + w * (1 - thin) : l + w * (1 - thin) / 2, b = a + w * thin, ya = n == 2 && i == 1 ? low : 0, yb = n == 2 && i == 0 ? low : 0; var g = new StreamGeometry();
            using (var d = g.Open()) { d.BeginFigure(new Point(a, full.Top + ya), true, true); d.PolyLineTo(new[] { new Point(b, full.Top + yb), new Point(b, full.Bottom - yb), new Point(a, full.Bottom - ya) }, true, true); } dc.DrawGeometry(shard, null, g);
        }
        Bar(dc); Dots(dc, true);
    }
    void Panel(DrawingContext dc)
    {
        double p = Goo.Clamp(t / .6), e = 1 - Math.Pow(1 - p, 3), x = 0, y = 0, o = 1; if (t == Rest) e = p = kind == "Off" ? 1 : .55;
        if (kind == "Cascade")
        {
            for (int i = 0; i < 3; i++) { double q = t == Rest ? .5 - i * .12 : p * 1.5 - .1 - i * .2; Window(dc, new Rect(W / 2 - 26, 33 - i * 12.5 + (1 - Swing(q)) * 24, 52, 10.5), 3, q * 5); }
            Bar(dc); Dots(dc, true); return;
        }
        if (kind == "Pop")
        {
            for (int i = 0; i < 6; i++) { double q = t == Rest ? .5 : p * 1.5 - .1 - i * .1, s = Swing(q); if (t == Rest && i > 3) s = i == 4 ? .55 : .25; Window(dc, Around(W / 2 + (i % 3 - 1) * 18, 38 - i / 3 * 19, 16 * s, 16 * s), 4, q * 5); }
            Bar(dc); Dots(dc, true); return;
        }
        if (kind == "Liquid") // a drop shoots up from the bar and spreads
        {
            double q = t == Rest ? .5 : p, hi = Swing((q - .1) * 1.5), wi = Swing((q - .2) * 1.4), w = Mix(9, 52, wi), h = Mix(9, 36, hi), low = Mix(H - 9, 45, Goo.Smooth(q / .2)), neck = 1 - Goo.Smooth((q - .75) / .1); if (t == Rest) { w = 40; h = 34; neck = 1; }
            if (neck > 0) dc.DrawRectangle(win, null, Around(W / 2, 48, 5 * neck, 8)); Window(dc, new Rect(W / 2 - w / 2, low - h, w, h), Math.Min(Math.Min(w, h) / 2, Mix(14, 7, Goo.Clamp(wi))), 1); Bar(dc); Dots(dc, true); return;
        }
        if (kind == "Slide") { y = (1 - e) * 30; o = e * 1.6; } else if (kind == "Fade") o = e; else if (kind == "Spring") { y = (1 - Swing(p * 1.3)) * 34; o = p * 5; } else if (kind == "Side") { x = -(1 - e) * 50; o = e * 1.6; }
        Window(dc, new Rect(W / 2 - 26 + x, 9 + y, 52, 36), 5, o); Bar(dc); Dots(dc, true);
    }
    void Hover(DrawingContext dc)
    {
        double p = Goo.Clamp(t), k = kind == "Off" ? 0 : Math.Sin(Math.PI * Goo.Smooth(p)), turn = 0;
        if (kind == "Bouncy") { k = p < .7 ? Swing(p * 1.6) : 1 - Goo.Smooth((p - .7) / .3); turn = 9 * Math.Sin(p * 12) * (1 - p); }
        double wob = kind == "Jelly" ? (t == Rest ? -.16 : .3 * Math.Exp(-4 * p) * Math.Cos(26 * p) * Goo.Smooth(p / .05) * (1 - Goo.Smooth((p - .85) / .15))) : 0; if (kind == "Jelly") k *= .7; if (kind == "Neon") k = t == Rest ? 1 : Goo.Smooth(p / .2) * (1 - Goo.Smooth((p - .85) / .15)) * (p > .24 && p < .28 || p > .34 && p < .37 ? .3 : 1);
        dc.DrawRoundedRectangle(bar, null, Around(W / 2, H - 20, 90, 24), 8, 8);
        double s = kind == "Glow" || kind == "Neon" ? 14 : 14 + 11 * k, thin = kind == "Flip" ? t == Rest ? .55 : Math.Abs(Math.Cos(Math.PI * Swing(p * 1.3))) : 1;
        if (kind == "Glow") dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(230 * k), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, new Point(W / 2, H - 20), 24, 24);
        foreach (int i in new[] { -1, 1 }) dc.DrawRoundedRectangle(icon, null, Around(W / 2 + i * (26 + (s - 14) * .3), H - 20, 14, 14), 4, 4);
        dc.PushTransform(new RotateTransform(turn, W / 2, H - 20)); dc.DrawRoundedRectangle(win, null, new Rect(W / 2 - s * (1 + wob) * thin / 2, H - 13 - s * (1 - wob), s * (1 + wob) * thin, s * (1 - wob)), s * .28 * thin, s * .28); dc.Pop();
        if (kind == "Neon") { dc.PushOpacity(k); foreach (var q in new[] { tube, hot }) dc.DrawRoundedRectangle(null, q, new Rect(W / 2 - s / 2 - 2.5, H - 15.5 - s, s + 5, s + 5), 6, 6); dc.Pop(); }
    }
    public static void Fill(ListBox list, string set, params string[] kinds)
    {
        foreach (var k in kinds)
        {
            var d = new Demo(set, k); var sp = new StackPanel(); sp.Children.Add(d);
            sp.Children.Add(new TextBlock { Text = k, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 2), FontSize = 13 });
            var it = new ListBoxItem { Tag = k, Content = sp }; System.Windows.Automation.AutomationProperties.SetName(it, k);
            it.MouseEnter += delegate { d.Play(); }; it.Selected += delegate { d.Play(); }; list.Items.Add(it);
        }
    }
}
