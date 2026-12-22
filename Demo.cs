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
    static readonly Brush desk = Dock.B("#22FFFFFF"), bar = Dock.B("#66FFFFFF"), icon = Dock.B("#CCFFFFFF"), win = Dock.B("#F2F4F4F6"), line = Dock.B("#33000000");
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
    void Draw() { Paint(delegate(DrawingContext dc) { dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), 7, 7)); dc.DrawRectangle(desk, null, new Rect(0, 0, W, H)); if (set == "Launch") Launch(dc); else if (set == "Panel") Panel(dc); else Hover(dc); dc.Pop(); }); }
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
        else if (kind == "Water drop") { double w = Mix(9 + 4 * up, full.Width, o), h = Mix(9 + 5 * up, full.Height, Goo.Smooth((p - .42) / .42)); Window(dc, Around(W / 2, Mix(y, 26, o), w, h), Mix(Math.Min(w, h) / 2, 4, o), 1); }
        else if (kind == "Line") { double u = Goo.Smooth(p / .34), s = Goo.Smooth((p - .36) / .44); if (u > .02) Window(dc, new Rect(W / 2 - Mix(.8, full.Width / 2, s), Mix(H - 15, 7, u), Mix(1.6, full.Width, s), Mix(0, Mix(H - 22, full.Height, s), u)), Mix(.8, 4, s), 1); }
        else if (kind == "Portal")
        {
            double r = Mix(6 * Goo.Smooth(p / .2), 46, Goo.Smooth((p - .34) / .5)), cy = Mix(H - 12, 26, up), left = 1 - Goo.Smooth((p - .74) / .2);
            dc.PushClip(new EllipseGeometry(new Point(W / 2, cy), r, r)); if (o > 0) Window(dc, full, 4, 1); dc.Pop(); if (left <= 0) return; dc.PushOpacity(left); dc.DrawEllipse(null, ring, new Point(W / 2, cy), r, r); dc.DrawEllipse(null, halo, new Point(W / 2, cy), r, r);
            for (int i = 0; i < 9; i++) { double a = i * .7 + p * 9, f = r + 3 + (i * 5 + p * 60) % 11; dc.DrawEllipse(win, null, new Point(W / 2 + f * Math.Cos(a), cy + f * Math.Sin(a)), .9, .9); }
            dc.Pop();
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
    void Panel(DrawingContext dc)
    {
        double p = Goo.Clamp(t / .6), e = 1 - Math.Pow(1 - p, 3), x = 0, y = 0, o = 1; if (t == Rest) e = p = kind == "Off" ? 1 : .55;
        if (kind == "Cascade")
        {
            for (int i = 0; i < 3; i++) { double q = t == Rest ? .5 - i * .12 : p * 1.5 - .1 - i * .2; Window(dc, new Rect(W / 2 - 26, 33 - i * 12.5 + (1 - Swing(q)) * 24, 52, 10.5), 3, q * 5); }
            Bar(dc); Dots(dc, true); return;
        }
        if (kind == "Rise") { y = (1 - e) * 30; o = e * 1.6; } else if (kind == "Fade") o = e; else if (kind == "Spring") { y = (1 - Swing(p * 1.3)) * 34; o = p * 5; } else if (kind == "Side") { x = -(1 - e) * 50; o = e * 1.6; }
        Window(dc, new Rect(W / 2 - 26 + x, 9 + y, 52, 36), 5, o); Bar(dc); Dots(dc, true);
    }
    void Hover(DrawingContext dc)
    {
        double p = Goo.Clamp(t), k = kind == "Off" ? 0 : Math.Sin(Math.PI * Goo.Smooth(p)), turn = 0;
        if (kind == "Bouncy") { k = p < .7 ? Swing(p * 1.6) : 1 - Goo.Smooth((p - .7) / .3); turn = 9 * Math.Sin(p * 12) * (1 - p); }
        double wob = kind == "Jelly" ? (t == Rest ? -.16 : .3 * Math.Exp(-4 * p) * Math.Cos(26 * p) * Goo.Smooth(p / .05) * (1 - Goo.Smooth((p - .85) / .15))) : 0; if (kind == "Jelly") k *= .7; if (kind == "Neon") k = t == Rest ? 1 : Goo.Smooth(p / .2) * (1 - Goo.Smooth((p - .85) / .15)) * (p > .24 && p < .28 || p > .34 && p < .37 ? .3 : 1);
        dc.DrawRoundedRectangle(bar, null, Around(W / 2, H - 20, 90, 24), 8, 8);
        double s = kind == "Glow" || kind == "Neon" ? 14 : 14 + 11 * k;
        if (kind == "Glow") dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(230 * k), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, new Point(W / 2, H - 20), 24, 24);
        foreach (int i in new[] { -1, 1 }) dc.DrawRoundedRectangle(icon, null, Around(W / 2 + i * (26 + (s - 14) * .3), H - 20, 14, 14), 4, 4);
        dc.PushTransform(new RotateTransform(turn, W / 2, H - 20)); dc.DrawRoundedRectangle(win, null, new Rect(W / 2 - s * (1 + wob) / 2, H - 13 - s * (1 - wob), s * (1 + wob), s * (1 - wob)), s * .28, s * .28); dc.Pop();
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
