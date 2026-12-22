using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Our own mouse pointers. Windows itself draws and moves them, just like its own, so they cannot lag behind the hand:
// each one is drawn here once, written to a cursor file and given to Windows, which plays its frames. Nothing runs while you move the mouse.
public static class Pointer
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadImage(IntPtr mod, string file, int what, int w, int h, int how);
    [DllImport("user32", SetLastError = true)] static extern bool SetSystemCursor(IntPtr c, int id);
    [DllImport("user32")] static extern bool SystemParametersInfo(uint what, uint a, IntPtr b, uint how);
    [DllImport("user32")] static extern IntPtr LoadCursor(IntPtr mod, IntPtr id);
    [DllImport("user32")] static extern bool GetIconInfo(IntPtr c, out INFO i);
    [DllImport("gdi32")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct INFO { public bool icon; public int x, y; public IntPtr mask, colour; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, w, h, row; public short planes, bits; public IntPtr px; }

    // What Windows calls them. The first five are on screen most of the time: those move.
    public static readonly Dictionary<string, int> Roles = new Dictionary<string, int> { { "arrow", 32512 }, { "hand", 32649 }, { "text", 32513 }, { "wait", 32514 }, { "start", 32650 }, { "cross", 32515 }, { "up", 32516 }, { "nwse", 32642 }, { "nesw", 32643 }, { "we", 32644 }, { "ns", 32645 }, { "all", 32646 }, { "no", 32648 }, { "help", 32651 } };
    static readonly string[] moving = { "arrow", "hand", "text", "wait", "start" };
    public const double Turn = 1.6; static int Step(string role, double k) { return k <= 2 && (role == "arrow" || role == "hand" || role == "wait") ? 1 : 2; } // seconds until a pointer is back where it began; how many sixtieths of a second a frame stays (Windows knows nothing shorter than one); very large ones would take too much memory
    static string worn; static int turn, wide; static readonly object one = new object(); // worn: which ones Windows has now; wide: their size in pixels
    static readonly string Marker = Path.Combine(Settings.Dir, "cursor.on"); // there as long as Windows has ours, so they can be taken back after a crash

    public static void Wear(Settings s, double dpi)
    {
        int me = Interlocked.Increment(ref turn); if (!s.Cursor || s.CursorStyle == "Windows") { Undo(); return; }
        string style = s.CursorStyle, colour = s.CursorColour, key = style + " " + (int)s.CursorSize + " " + Math.Round(dpi * 100) + colour.Replace('#', ' ') + (s.CursorMoves ? "" : " still"); // also a folder: no space at the end
        double k = Math.Min(5, s.CursorSize / 100 * dpi); bool moves = s.CursorMoves;
        var t = new Thread(delegate() // drawing them takes a moment
        {
            lock (one)
                try
                {
                    if (me != turn || key == worn) return; string all = Path.Combine(Settings.Dir, "cursors"), dir = Path.Combine(all, Update.Name(Update.Mine) + " " + key);
                    bool made = File.Exists(Path.Combine(dir, "done")); if (!made) { if (Directory.Exists(all)) Directory.Delete(all, true); Directory.CreateDirectory(dir); }
                    worn = null; File.WriteAllText(Marker, "");
                    foreach (var r in Roles) // the arrow comes first and is there at once; the others follow while you look at it
                    {
                        if (me != turn) return; string file = Path.Combine(dir, r.Key + ".ani"); if (!made) File.WriteAllBytes(file, Make(style, r.Key, k, colour, moves && moving.Contains(r.Key)));
                        var c = LoadImage(IntPtr.Zero, file, 2, 0, 0, 0x10); if (c == IntPtr.Zero || !SetSystemCursor(c, r.Value)) throw new System.ComponentModel.Win32Exception(); // from then on it belongs to Windows
                    }
                    if (!made) File.WriteAllText(Path.Combine(dir, "done"), ""); worn = key; wide = Across(k);
                }
                catch (Exception e) { App.Log(e); Bare(); } // rather the ordinary ones than half a set
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); } // drawing gave this thread one, which would stay
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    static void Bare() { worn = null; SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); File.Delete(Marker); } // Windows puts back the ones chosen in its own settings
    public static void Undo() { lock (one) if (File.Exists(Marker)) Bare(); }
    public static void Off() { Interlocked.Increment(ref turn); Undo(); } // when Electron ends
    public static void Check(Settings s, double dpi) // Windows puts its own back after signing in or a change of theme
    {
        if (worn == null) return; INFO i; if (!GetIconInfo(LoadCursor(IntPtr.Zero, (IntPtr)32512), out i)) return;
        BITMAP b; bool ours = GetObject(i.colour, Marshal.SizeOf(typeof(BITMAP)), out b) != 0 && b.w == wide; DeleteObject(i.colour); DeleteObject(i.mask);
        if (!ours) { worn = null; Wear(s, dpi); }
    }

    // ---------- the files ----------
    static int Across(double k) { return (int)Math.Round(Field * k); }
    public static byte[] Make(string style, string role, double k, string colour, bool moves)
    {
        int step = Step(role, k), n = moves ? (int)(Turn * 60 / step) : 1, size = Across(k); var hot = Hot(style, role); int x = (int)Math.Round(hot.X * k), y = (int)Math.Round(hot.Y * k);
        var frames = new List<byte[]>(); var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        for (int i = 0; i < n; i++)
        {
            var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.PushTransform(new ScaleTransform(k, k)); Draw(dc, style, role, moves ? (double)i / n : .2, colour); dc.Pop(); }
            target.Clear(); target.Render(v); var px = new byte[size * size * 4]; new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0).CopyPixels(px, size * 4, 0); frames.Add(One(px, size, x, y));
        }
        var m = new MemoryStream(); var w = new BinaryWriter(m); Action<string> tag = q => w.Write(System.Text.Encoding.ASCII.GetBytes(q));
        tag("RIFF"); w.Write(4 + 8 + 36 + 12 + frames.Sum(f => 8 + f.Length)); tag("ACON"); tag("anih"); foreach (var v in new[] { 36, 36, n, n, 0, 0, 0, 0, step, 1 }) w.Write(v);
        tag("LIST"); w.Write(4 + frames.Sum(f => 8 + f.Length)); tag("fram"); foreach (var f in frames) { tag("icon"); w.Write(f.Length); w.Write(f); }
        return m.ToArray();
    }
    static byte[] One(byte[] px, int size, int x, int y) // one picture the way a .cur file has it: upside down, and a mask after it
    {
        int row = (size + 31) / 32 * 4; var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write((short)0); w.Write((short)2); w.Write((short)1); w.Write((byte)size); w.Write((byte)size); w.Write((short)0); w.Write((short)x); w.Write((short)y); w.Write(40 + px.Length + row * size); w.Write(22);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(px.Length + row * size); for (int i = 0; i < 4; i++) w.Write(0);
        for (int j = size - 1; j >= 0; j--) w.Write(px, j * size * 4, size * 4);
        for (int j = size - 1; j >= 0; j--) { var line = new byte[row]; for (int i = 0; i < size; i++) if (px[(j * size + i) * 4 + 3] == 0) line[i / 8] |= (byte)(128 >> i % 8); w.Write(line); }
        return m.ToArray(); // an even number of bytes, as the file wants it
    }

    // ---------- the drawings ----------
    // On a field of 48 by 48; an ordinary arrow is some 19 high.
    public const double Field = 48; static readonly Point tip = new Point(11, 8), finger = new Point(20, 8), centre = new Point(24, 24);
    public static readonly string[] Styles = { "Glass", "Liquid metal", "Opal", "Neon", "Plasma", "Aurora", "Hologram", "Ember", "Lava", "Sunset", "Frost", "Ocean", "Drop", "Galaxy", "Gold", "Emerald", "Midnight", "Carbon", "Rainbow", "Candy", "Sakura", "Paper plane", "Blade", "Dot", "Halo", "Crosshair", "Pixel" };
    static bool Round(string style) { return style == "Dot" || style == "Crosshair" || style == "Halo"; }
    public static Point Hot(string style, string role) { return role == "arrow" || role == "start" || role == "help" ? Round(style) ? centre : tip : role == "hand" ? Round(style) ? centre : finger : role == "up" ? new Point(24, 14) : centre; }

    static readonly Dictionary<string, Geometry> shapes = new Dictionary<string, Geometry>();
    static Geometry Poly(params double[] p) { var s = new StreamGeometry(); using (var c = s.Open()) { c.BeginFigure(new Point(p[0], p[1]), true, true); for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i], p[i + 1]), true, true); } return s; }
    static Geometry Box(double x, double y, double w, double h, double r) { return new RectangleGeometry(new Rect(x, y, w, h), r, r); }
    static Geometry Join(params Geometry[] all) { var g = all[0]; foreach (var a in all.Skip(1)) g = Geometry.Combine(g, a, GeometryCombineMode.Union, null, .02, ToleranceType.Absolute); return g; }
    static Geometry Put(Geometry g, Transform t) { g = g.Clone(); g.Transform = t; return g.GetFlattenedPathGeometry(.02, ToleranceType.Absolute); }
    static Geometry Shift(Geometry g, Point p) { return Put(g, new TranslateTransform(p.X, p.Y)); }
    static Geometry Line(double x1, double y1, double x2, double y2, double thick) { return new LineGeometry(new Point(x1, y1), new Point(x2, y2)).GetWidenedPathGeometry(new Pen(Brushes.Black, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, .02, ToleranceType.Absolute); }
    static Geometry Shape(string style, string role) // around its own hot spot
    {
        string form = role == "arrow" || role == "start" || role == "help" ? style == "Drop" ? "drop" : style == "Paper plane" ? "plane" : style == "Blade" ? "blade" : style == "Windows" || style == "Midnight" || style == "Gold" || style == "Rainbow" || style == "Ember" || style == "Candy" ? "classic" : style == "Opal" || style == "Lava" || style == "Sunset" || style == "Ocean" || style == "Carbon" || style == "Sakura" ? "soft" : "kite" : role;
        lock (shapes)
        {
            Geometry g; if (shapes.TryGetValue(form, out g)) return g;
            if (form == "kite") g = Poly(0, 0, 17, 7.3, 9.4, 10.2, 6.6, 17.9);
            else if (form == "classic") g = Poly(0, 0, 0, 17.4, 4.1, 13.6, 6.9, 19.8, 9.7, 18.5, 7, 12.5, 12.6, 12.1);
            else if (form == "soft") { g = Poly(1.6, 1.6, 15.4, 7.6, 8.9, 10, 6.4, 16.3); g = Join(g, g.GetWidenedPathGeometry(new Pen(Brushes.Black, 3.4) { LineJoin = PenLineJoin.Round }, .02, ToleranceType.Absolute)); }
            else if (form == "plane") g = Poly(0, 0, 20, 8.6, 11.2, 11.4, 8.4, 20.2);
            else if (form == "blade") g = Put(Join(Poly(0, 0, 3.4, -2, 15.6, -2, 15.6, 2, 3.4, 2), Box(15, -4.8, 2.4, 9.6, 1.2), Box(17, -1.25, 5.4, 2.5, .8), Box(21.6, -1.8, 3.6, 3.6, 1.8)), new RotateTransform(45));
            else if (form == "drop") { var s = new StreamGeometry(); using (var c = s.Open()) { c.BeginFigure(new Point(0, 0), true, true); c.BezierTo(new Point(6.5, .8), new Point(16.6, 3.6), new Point(16.6, 10.6), true, true); c.ArcTo(new Point(4.8, 12.6), new Size(6.1, 6.1), 0, false, SweepDirection.Clockwise, true, true); c.BezierTo(new Point(3, 9.4), new Point(.8, 5), new Point(0, 0), true, true); } g = s; }
            else if (form == "hand") g = Join(Box(-2.1, 0, 4.2, 15, 2.1), Box(2, 7.2, 4.1, 9, 2), Box(6, 8.1, 3.9, 9, 1.9), Box(9.8, 9.6, 3.6, 8, 1.8), Box(-2.1, 11.6, 15.5, 11, 4.8), Line(-4.6, 11.6, 1.4, 18.2, 4));
            else if (form == "text") g = Join(Box(-.95, -9.4, 1.9, 18.8, .9), Line(-3.1, -9.2, 3.1, -9.2, 1.7), Line(-3.1, 9.2, 3.1, 9.2, 1.7));
            else if (form == "cross") g = Join(Box(-.9, -10, 1.8, 20, .9), Box(-10, -.9, 20, 1.8, .9));
            else if (form == "up") g = Poly(0, 0, 6.2, 7.6, 2, 7.6, 2, 19, -2, 19, -2, 7.6, -6.2, 7.6);
            else if (form == "no") g = Geometry.Combine(Geometry.Combine(new EllipseGeometry(new Point(), 9.6, 9.6), new EllipseGeometry(new Point(), 6.6, 6.6), GeometryCombineMode.Exclude, null, .02, ToleranceType.Absolute), Line(-5.4, -5.4, 5.4, 5.4, 3), GeometryCombineMode.Union, null, .02, ToleranceType.Absolute);
            else
            {
                Geometry two = Poly(-11.6, 0, -6, -5.2, -6, -1.7, 6, -1.7, 6, -5.2, 11.6, 0, 6, 5.2, 6, 1.7, -6, 1.7, -6, 5.2);
                g = form == "all" ? Join(two, Put(two, new RotateTransform(90))) : Put(two, new RotateTransform(form == "ns" ? 90 : form == "nwse" ? 45 : form == "nesw" ? -45 : 0));
            }
            g = Goo.Ice(g.GetFlattenedPathGeometry(.02, ToleranceType.Absolute)); shapes[form] = g; return g;
        }
    }

    static byte B(double v) { return (byte)Math.Max(0, Math.Min(255, v)); }
    public static Color Mix(Color a, Color b, double k) { return Color.FromArgb(B(a.A + (b.A - a.A) * k), B(a.R + (b.R - a.R) * k), B(a.G + (b.G - a.G) * k), B(a.B + (b.B - a.B) * k)); }
    public static Color Fade(Color c, double a) { return Color.FromArgb(B(255 * a), c.R, c.G, c.B); }
    public static Color Hue(double h, double light = .6, double full = 1) // h once around is 1
    {
        h = (h % 1 + 1) % 1; Func<double, double> f = n => { double k = (n + h * 12) % 12; return light - full * Math.Min(light, 1 - light) * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)); };
        return Color.FromRgb(B(255 * f(0)), B(255 * f(8)), B(255 * f(4)));
    }
    public static string Name(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
    static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
    static Brush Fill(Color c) { return Goo.Ice(new SolidColorBrush(c)); }
    static Pen Ink(Color c, double w) { return Goo.Ice(new Pen(Fill(c), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }); }
    static Brush Flow(double move, double angle, double length, params Color[] all) // bands of colour that run through it and come round again
    {
        var g = new GradientStopCollection(); for (int i = 0; i <= all.Length; i++) g.Add(new GradientStop(all[i % all.Length], (double)i / all.Length));
        double a = angle * Math.PI / 180; var way = new Vector(Math.Cos(a) * length, Math.Sin(a) * length); var from = new Point() + way * move;
        return Goo.Ice(new LinearGradientBrush(g, from, from + way) { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat });
    }
    static Brush Glint(Color c, double a) { return Goo.Ice(new RadialGradientBrush(Fade(c, a), Fade(c, 0))); }
    static Brush Down(Color a, Color b, double h = 20) { return Goo.Ice(new LinearGradientBrush(a, b, new Point(0, 0), new Point(h * .35, h)) { MappingMode = BrushMappingMode.Absolute }); }
    static void Star(DrawingContext dc, double x, double y, double r, Brush b) // four points
    {
        if (r < .15) return; var s = new StreamGeometry(); double q = r * .24;
        using (var c = s.Open()) { c.BeginFigure(new Point(x, y - r), true, true); foreach (var p in new[] { new Point(x + q, y - q), new Point(x + r, y), new Point(x + q, y + q), new Point(x, y + r), new Point(x - q, y + q), new Point(x - r, y), new Point(x - q, y - q) }) c.LineTo(p, true, true); }
        dc.DrawGeometry(b, null, s);
    }
    static double Rnd(int i, int j) { double v = Math.Sin(i * 127.1 + j * 311.7) * 43758.5453; return v - Math.Floor(v); }

    public static void Draw(DrawingContext dc, string style, string role, double t, string colour)
    {
        Color? own = string.IsNullOrEmpty(colour) ? (Color?)null : C(colour); var hot = Hot(style, role);
        if (style == "Pixel" && (role == "arrow" || role == "start" || role == "hand" || role == "help")) { Pixels(dc, role, t, own ?? C("#5CE1FF")); if (role == "start") Ring(dc, style, new Point(33, 30), 4.6, t, own); if (role == "help") Ask(dc, style, t, own); return; }
        if (role == "wait") { Ring(dc, style, centre, 9.5, t, own); return; }
        dc.PushTransform(new TranslateTransform(hot.X, hot.Y));
        if (Round(style) && (role == "arrow" || role == "start" || role == "help" || role == "hand")) Aim(dc, style, role == "hand", t, own); else Clad(dc, style, Shape(style, role), t, own, role == "text" || role == "cross");
        if (role == "hand" && !Round(style)) { var p = Ink(style == "Neon" ? Fade(own ?? C("#FF4FD8"), .8) : Fade(Colors.Black, style == "Glass" ? .3 : .22), .7); foreach (var x in new[] { 2.1, 6.1, 9.9 }) dc.DrawLine(p, new Point(x, x < 3 ? 11 : 12), new Point(x, 14.6)); }
        dc.Pop();
        if (role == "start") Ring(dc, style, Round(style) ? new Point(37, 36) : new Point(33, 31), 4.6, t, own);
        if (role == "help") Ask(dc, style, t, own);
    }
    static void Ask(DrawingContext dc, string style, double t, Color? own)
    {
        var q = new FormattedText("?", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 15, Brushes.Black, 1).BuildGeometry(new Point(28, 20)).GetFlattenedPathGeometry(.02, ToleranceType.Absolute);
        Clad(dc, style, Goo.Ice(q), t, own, true);
    }

    // Paints one shape in the material of a style. thin: narrow, so an edge around it matters more than what is inside
    static void Clad(DrawingContext dc, string style, Geometry g, double t, Color? own, bool thin)
    {
        double wave = .5 + .5 * Math.Sin(t * 2 * Math.PI), e = thin ? .75 : 1;
        for (int i = 0; i < 3; i++) { dc.PushTransform(new TranslateTransform(.5, 1.1)); dc.DrawGeometry(null, Ink(Color.FromArgb(30, 0, 0, 0), 5.4 - i * 1.6), g); dc.Pop(); } // a soft shadow, so it shows on white too
        Action<Color, double> glow = (c, a) => { for (int i = 0; i < 5; i++) dc.DrawGeometry(null, Ink(Fade(c, a * (.05 + .035 * i)), (11 - i * 2) * (thin ? .8 : 1)), g); };
        Action<Color, double> edge = (c, w) => dc.DrawGeometry(null, Ink(c, w * e), g); bool main = g == Shape(style, "arrow"); // the arrow itself, not one of the other pointers
        Action<Color> run = c => { double round = Length(g); const double w = 2; dc.DrawGeometry(null, Goo.Ice(new Pen(Fill(Mix(c, Colors.White, .35)), w) { DashStyle = new DashStyle(new[] { round * .16 / w, round * .84 / w }, -t * round / w), DashCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }), g); }; // a light that runs along the edge
        if (style == "Glass")
        {
            var c = own ?? C("#DCEBFF"); edge(Color.FromArgb(120, 10, 14, 24), 3.4); dc.DrawGeometry(Down(Fade(Mix(c, Colors.White, .5), .72), Fade(c, .34)), null, g);
            dc.PushClip(g); dc.DrawGeometry(Flow(t, 32, 46, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(215, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, g); edge(Color.FromArgb(80, 255, 255, 255), 3.6); dc.Pop(); edge(Color.FromArgb(245, 255, 255, 255), 1.25);
        }
        else if (style == "Liquid metal")
        {
            var c = own ?? Colors.White; Func<double, Color> m = v => Mix(Colors.Black, c, v); edge(C("#E6101216"), 3);
            dc.DrawGeometry(Flow(t, 58, 24, m(.30), m(.62), m(1), m(.42), m(.16), m(.55), m(.86), m(.24)), null, g); dc.PushClip(g); edge(Color.FromArgb(150, 255, 255, 255), 1.6); dc.Pop();
        }
        else if (style == "Neon")
        {
            var c = own ?? Mix(C("#FF4FD8"), C("#7A5CFF"), wave); glow(c, .8 + .7 * wave); dc.DrawGeometry(Fill(Color.FromArgb(235, 12, 8, 24)), null, g); edge(c, 2.1); edge(Mix(c, Colors.White, .75), .8);
        }
        else if (style == "Aurora")
        {
            var c = own; glow(c ?? Hue(.45 + .15 * wave), .6); edge(C("#8C0A1420"), 3.2);
            dc.DrawGeometry(c == null ? Flow(t, 52, 34, C("#38F0A8"), C("#2BC8F2"), C("#7B6CFF"), C("#E05CF0"), C("#7B6CFF"), C("#2BC8F2")) : Flow(t, 52, 34, c.Value, Mix(c.Value, Colors.White, .55), c.Value, Mix(c.Value, Colors.Black, .35)), null, g); edge(Color.FromArgb(240, 255, 255, 255), 1.2);
        }
        else if (style == "Ember")
        {
            var c = own ?? C("#FF6A1A"); glow(c, .7 + .35 * Math.Sin(t * 6 * Math.PI) * .5 + .3 * wave); edge(C("#D92A0A04"), 2.9);
            dc.DrawGeometry(Flow(-t, 90, 42, Mix(c, C("#FFF2B0"), .85), Mix(c, C("#FFD040"), .5), c, Mix(c, C("#7A0A10"), .55), c, Mix(c, C("#FFD040"), .5)), null, g); edge(Mix(c, C("#FFF0C0"), .7), .9);
            var b = g.Bounds; for (int i = 0; i < 6 && !thin; i++) { double u = (t + Rnd(i, 1)) % 1, x = b.X + b.Width * (.1 + .8 * Rnd(i, 2)) + 2 * Math.Sin((u + Rnd(i, 3)) * 7), y = b.Y + b.Height * .75 - u * 17; double r = 1.1 * (1 - u) * Goo.Smooth(u * 6); dc.DrawEllipse(Fill(Mix(c, C("#FFE080"), .6)), null, new Point(x, y), r, r); }
        }
        else if (style == "Frost")
        {
            var c = own ?? C("#8FD8FF"); glow(c, .55); edge(C("#A0123050"), 3.1); dc.DrawGeometry(Down(Colors.White, c), null, g);
            dc.PushClip(g); var line = Ink(Color.FromArgb(150, 255, 255, 255), .7); for (int i = 0; i < 5; i++) dc.DrawLine(line, new Point(-14, i * 6 - 12), new Point(18, i * 6 + 5 + (i % 2) * 5)); dc.DrawGeometry(Flow(t, 30, 60, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(190, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, g); dc.Pop(); edge(Color.FromArgb(250, 255, 255, 255), 1.1);
            var b = g.Bounds; for (int i = 0; i < 4 && !thin; i++) { double u = (t + i * .25) % 1; Star(dc, b.X + b.Width * new[] { 1.02, .3, .86, .12 }[i], b.Y + b.Height * new[] { .12, .98, .84, .62 }[i], 3 * Math.Sin(Math.PI * Goo.Clamp(u * 1.8)), Fill(Color.FromArgb(235, 255, 255, 255))); }
        }
        else if (style == "Drop")
        {
            var c = own ?? C("#2F9BFF"); double k = .035 * Math.Sin(t * 2 * Math.PI); dc.PushTransform(thin ? Transform.Identity : new ScaleTransform(1 + k, 1 - k)); edge(Fade(Mix(c, Colors.Black, .72), .75), 2.7);
            dc.DrawGeometry(Down(Mix(c, Colors.White, .62), Mix(c, Colors.Black, .12)), null, g); dc.PushClip(g); dc.DrawEllipse(Goo.Ice(new RadialGradientBrush(Fade(Mix(c, Colors.White, .85), .95), Fade(Colors.White, 0))), null, new Point(12.4 + Math.Cos(t * 2 * Math.PI), 13.4 + Math.Sin(t * 2 * Math.PI)), 5.6, 4.4); edge(Color.FromArgb(120, 255, 255, 255), 2.2); dc.Pop();
            edge(Color.FromArgb(225, 255, 255, 255), .8); if (!thin) dc.DrawEllipse(Fill(Color.FromArgb(235, 255, 255, 255)), null, new Point(7.2, 5.6), 1.5, .95); dc.Pop();
        }
        else if (style == "Galaxy")
        {
            var c = own ?? C("#8A4DFF"); glow(c, .6 + .35 * wave); edge(C("#E0060312"), 3); dc.DrawGeometry(Flow(t, 40, 40, C("#140A33"), Mix(c, C("#140A33"), .45), c, Mix(c, C("#FF5CA8"), .55), c, Mix(c, C("#140A33"), .45)), null, g);
            dc.PushClip(g); for (int i = 0; i < 12; i++) { double u = (t + Rnd(i, 7)) % 1; double r = .65 * Math.Sin(Math.PI * u); dc.DrawEllipse(Brushes.White, null, new Point(-6 + 24 * Rnd(i, 5), -2 + 24 * Rnd(i, 6)), r, r); } dc.Pop(); edge(Mix(c, Colors.White, .75), 1);
            if (!thin) { double a = t * 2 * Math.PI; var b = g.Bounds; Star(dc, b.X + b.Width * .55 + Math.Cos(a) * (b.Width * .62 + 1.5), b.Y + b.Height * .52 + Math.Sin(a) * (b.Height * .5), 2.6, Brushes.White); }
        }
        else if (style == "Gold")
        {
            var c = own ?? C("#FFC93C"); edge(Mix(c, C("#2A1600"), .85), 3); dc.DrawGeometry(Down(Mix(c, Colors.White, .55), Mix(c, C("#8A4B00"), .6)), null, g);
            dc.PushClip(g); dc.DrawGeometry(Flow(t, 24, 64, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(240, 255, 255, 240), Color.FromArgb(0, 255, 255, 255)), null, g); dc.Pop(); edge(Mix(c, Colors.White, .7), .9);
            if (!thin) Star(dc, 1.2, 2, 5.4 * Math.Pow(Math.Max(0, Math.Sin(t * 2 * Math.PI)), 3), Brushes.White);
        }
        else if (style == "Midnight")
        {
            var c = own ?? C("#7FA6FF"); glow(c, .35); dc.DrawGeometry(Down(C("#1B2447"), C("#060914")), null, g); edge(C("#D8E2FF"), 1.5); if (!thin) run(c);
        }
        else if (style == "Opal")
        {
            Func<string, Color> o = h => own == null ? C(h) : Mix(Mix(own.Value, Colors.White, .4), C(h), .3); glow(own ?? Hue(t, .75), .4); edge(C("#A02C2648"), 3); dc.DrawGeometry(Flow(t, 48, 40, o("#FFC4EA"), o("#C9B6FF"), o("#A2E2FF"), o("#B8FFE0"), o("#FFEFB0")), null, g);
            dc.PushClip(g); double a = t * 2 * Math.PI; var b = g.Bounds; dc.DrawEllipse(Glint(Colors.White, .8), null, new Point(b.X + b.Width * (.42 + .2 * Math.Cos(a)), b.Y + b.Height * (.4 + .18 * Math.Sin(a))), 6.4, 5); edge(Color.FromArgb(120, 255, 255, 255), 2.6); dc.Pop(); edge(Color.FromArgb(250, 255, 255, 255), 1.1);
        }
        else if (style == "Plasma")
        {
            var c = own ?? C("#9B5CFF"); var d = own == null ? C("#58E6FF") : Mix(c, Colors.White, .6); glow(c, .75 + .35 * wave); edge(C("#E00A0618"), 3); dc.DrawGeometry(Down(C("#34147A"), C("#0E0730")), null, g);
            dc.PushClip(g); var b = g.Bounds; for (int i = 0; i < 4; i++) { double a = (t * (i % 2 == 0 ? 1 : -1) + i * .27) * 2 * Math.PI; dc.DrawEllipse(Glint(i % 2 == 0 ? d : c, .95), null, new Point(b.X + b.Width * (.45 + .3 * Math.Cos(a)), b.Y + b.Height * (.45 + .3 * Math.Sin(a + i))), 5, 5); } dc.Pop(); edge(Mix(d, Colors.White, .35), 1.1);
            int beat = (int)(t * 24 + .001); for (int j = 0; j < 3 && !thin; j++) // sparks jump off its edge
            {
                Point p, along; ((PathGeometry)g).GetPointAtFractionLength(Rnd(beat / 2, j + 3), out p, out along); var way = new Vector(-along.Y, along.X); way.Normalize(); if (g.FillContains(p + way * .6)) way = -way;
                var s = new StreamGeometry(); using (var q = s.Open()) { q.BeginFigure(p, false, false); for (int i = 1; i < 5; i++) q.LineTo(p + way * i * 1.7 + new Vector(-way.Y, way.X) * (Rnd(beat * 7 + i, j) - .5) * 4.2, true, true); } dc.DrawGeometry(null, Ink(Fade(c, .4), 2.4), s); dc.DrawGeometry(null, Ink(Mix(d, Colors.White, .5), .8), s);
            }
        }
        else if (style == "Hologram")
        {
            var c = own ?? C("#46E6FF"); double slip = t > .62 && t < .655 ? 1.5 : t > .7 && t < .72 ? -1.1 : 0; glow(c, .45 + .3 * wave); dc.PushTransform(new TranslateTransform(slip, 0));
            foreach (var q in new[] { -1, 1 }) { dc.PushTransform(new TranslateTransform(q * (.8 + Math.Abs(slip)), 0)); edge(Fade(C(q < 0 ? "#FF3F6E" : "#3F7BFF"), .6), 1.1); dc.Pop(); }
            dc.DrawGeometry(Fill(Fade(Mix(c, Colors.Black, .82), .72)), null, g); dc.DrawGeometry(Down(Fade(c, .62), Fade(c, .2)), null, g); dc.PushClip(g); var b = g.Bounds; for (double y = b.Y - 2.4 + t * 10 % 1 * 2.4; y < b.Bottom; y += 2.4) dc.DrawRectangle(Fill(Fade(Colors.Black, .3)), null, new Rect(b.X - 1, y, b.Width + 2, .9));
            var no = Color.FromArgb(0, 255, 255, 255); dc.DrawGeometry(Flow(t, 90, 44, no, no, Color.FromArgb(200, 255, 255, 255), no, no), null, g); dc.Pop(); edge(Mix(c, Colors.White, .4), 1.2); dc.Pop();
        }
        else if (style == "Lava")
        {
            var c = own ?? C("#FF5A1F"); var dark = C("#3A0828"); glow(c, .55 + .3 * wave); edge(C("#E0240612"), 3); dc.DrawGeometry(Down(Mix(c, dark, .5), Mix(c, dark, .84)), null, g); dc.PushClip(g); var b = g.Bounds;
            for (int i = 0; i < 6; i++) { double r = 3.4 + 2.2 * Rnd(i, 8); var p = new Point(b.X + b.Width * (.1 + .15 * i), b.Y + b.Height * (.45 + .4 * Math.Sin((t + Rnd(i, 4)) * 2 * Math.PI))); dc.DrawEllipse(Glint(Mix(c, C("#FFD54A"), .55), 1), null, p, r * 1.5, r * 1.5); dc.DrawEllipse(Glint(C("#FFF3B8"), .85), null, p, r * .7, r * .7); }
            dc.Pop(); edge(Mix(c, C("#FFE9B0"), .65), 1);
        }
        else if (style == "Sunset")
        {
            Func<string, Color> o = h => own == null ? C(h) : Mix(own.Value, C(h), .35); glow(own ?? C("#FF7A5C"), .55); edge(C("#B0281030"), 3); dc.DrawGeometry(Flow(t, 72, 50, o("#FFD98A"), o("#FF9A5C"), o("#F0527C"), o("#8A45B8"), o("#F0527C"), o("#FF9A5C")), null, g); edge(Color.FromArgb(245, 255, 255, 255), 1.2);
        }
        else if (style == "Ocean")
        {
            var c = own ?? C("#1E9BE8"); edge(Fade(Mix(c, C("#021428"), .8), .85), 3); dc.DrawGeometry(Down(Mix(c, Colors.White, .86), Mix(c, Colors.White, .6)), null, g); dc.PushClip(g); var b = g.Bounds;
            for (int j = 0; j < 2; j++)
            {
                var s = new StreamGeometry(); using (var q = s.Open()) { q.BeginFigure(new Point(b.X - 1, b.Bottom + 1), true, true); for (double x = b.X - 1; x <= b.Right + 1; x += .7) q.LineTo(new Point(x, b.Y + b.Height * (.36 + .1 * j) + 1.5 * Math.Sin(x * .5 + (j == 0 ? 1 : -1) * t * 2 * Math.PI + j * 2)), true, true); q.LineTo(new Point(b.Right + 1, b.Bottom + 1), true, true); }
                dc.DrawGeometry(j == 0 ? Fill(Fade(Mix(c, Colors.White, .3), .8)) : Down(c, Mix(c, C("#04225A"), .7)), null, s);
            }
            for (int i = 0; i < 5; i++) { double u = (t + Rnd(i, 1)) % 1, r = .5 + .6 * Rnd(i, 2); dc.DrawEllipse(Fill(Fade(Colors.White, .75 * Math.Sin(Math.PI * u))), null, new Point(b.X + b.Width * (.15 + .5 * Rnd(i, 3)), b.Bottom - u * b.Height * .6), r, r); } dc.Pop(); edge(Color.FromArgb(245, 255, 255, 255), 1.2);
        }
        else if (style == "Emerald")
        {
            var c = own ?? C("#17C58A"); glow(c, .4); edge(Fade(Mix(c, Colors.Black, .86), .92), 2.9); dc.DrawGeometry(Down(Mix(c, Colors.White, .3), Mix(c, Colors.Black, .5)), null, g);
            if (main) // cut like a stone: each face catches the light in turn
            {
                var p = new[] { new Point(0, 0), new Point(17, 7.3), new Point(9.4, 10.2), new Point(6.6, 17.9) }; var m = new Point(6.7, 6.9);
                for (int i = 0; i < 8; i++) { Point a = p[i / 2], b = p[(i / 2 + 1) % 4], half = a + (b - a) / 2; double v = .5 + .5 * Math.Sin(t * 2 * Math.PI + i * 2.4); var f = new StreamGeometry(); using (var q = f.Open()) { q.BeginFigure(m, true, true); q.LineTo(i % 2 == 0 ? a : half, true, true); q.LineTo(i % 2 == 0 ? half : b, true, true); } dc.DrawGeometry(Fill(v > .5 ? Fade(Colors.White, (v - .5) * 1.15) : Fade(Colors.Black, (.5 - v) * .7)), Ink(Fade(Colors.White, .28), .35), f); }
            }
            edge(Mix(c, Colors.White, .75), 1); if (!thin) Star(dc, 3.2, 2.8, 4.6 * Math.Pow(Math.Max(0, Math.Sin(t * 2 * Math.PI)), 3), Brushes.White);
        }
        else if (style == "Carbon")
        {
            var c = own ?? C("#FF3B4E"); glow(c, .3); edge(C("#E6000000"), 3); dc.DrawGeometry(Down(C("#434955"), C("#14161C")), null, g); dc.PushClip(g); for (double x = -20; x < 34; x += 2.6) { dc.DrawLine(Ink(Color.FromArgb(46, 255, 255, 255), .9), new Point(x, -14), new Point(x + 34, 20)); dc.DrawLine(Ink(Color.FromArgb(70, 0, 0, 0), .9), new Point(x + 1.3, -14), new Point(x - 32.7, 20)); } dc.Pop(); edge(C("#9AA3B4"), 1.2); if (!thin) run(c);
        }
        else if (style == "Candy")
        {
            var c = own ?? C("#FF2F55"); var no = new GradientStopCollection(); foreach (var q in new[] { 0, .5 }) { var f = q == 0 ? c : Colors.White; no.Add(new GradientStop(f, q)); no.Add(new GradientStop(f, q + .5)); }
            edge(Fade(Mix(c, C("#3A0012"), .75), .88), 3); var way = new Vector(5.2, 5.2); var from = new Point() + way * (t * 2 % 1); dc.DrawGeometry(Goo.Ice(new LinearGradientBrush(no, from, from + way) { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat }), null, g); dc.DrawGeometry(Down(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 13), null, g); edge(Colors.White, 1.1);
        }
        else if (style == "Sakura")
        {
            var c = own ?? C("#FF86B4"); glow(c, .45); edge(Fade(Mix(c, C("#4A0C28"), .78), .85), 2.9); dc.DrawGeometry(Down(Mix(c, Colors.White, .85), c), null, g); dc.PushClip(g); edge(Color.FromArgb(120, 255, 255, 255), 2.6); dc.Pop(); edge(Color.FromArgb(245, 255, 255, 255), 1.1); var b = g.Bounds;
            for (int i = 0; i < 6 && !thin; i++) { double u = (t + Rnd(i, 1)) % 1; var p = new Point(b.X + b.Width * (.15 + .9 * Rnd(i, 2)) + 2.6 * Math.Sin((u + Rnd(i, 3)) * 2 * Math.PI), b.Y + b.Height * .4 + u * 19); dc.PushOpacity(Goo.Smooth(u * 6) * Goo.Smooth((1 - u) * 3)); dc.PushTransform(new RotateTransform(360 * (u + Rnd(i, 5)), p.X, p.Y)); dc.DrawEllipse(Fill(Mix(c, Colors.White, .45)), Ink(Fade(Mix(c, Colors.Black, .3), .6), .3), p, 2.1, 1.25); dc.Pop(); dc.Pop(); }
        }
        else if (style == "Paper plane")
        {
            var c = own ?? Colors.White; Func<string, Brush> o = h => Fill(own == null ? C(h) : Mix(C(h), c, .6)); if (!main) { edge(C("#C0384C68"), 2.8); dc.DrawGeometry(Down(Mix(c, Colors.White, .75), Mix(c, C("#A9BEDA"), .6)), null, g); edge(Color.FromArgb(240, 255, 255, 255), 1); return; }
            var s = new StreamGeometry(); using (var q = s.Open()) { q.BeginFigure(new Point(12.5, 14.5), false, false); q.BezierTo(new Point(17, 18), new Point(15, 24), new Point(20.5, 24.5), true, true); q.BezierTo(new Point(25, 25), new Point(25.5, 20), new Point(28.5, 21), true, true); }
            foreach (var q in new[] { 0, 1 }) dc.DrawGeometry(null, Goo.Ice(new Pen(Fill(q == 0 ? Color.FromArgb(110, 20, 32, 56) : Color.FromArgb(235, 255, 255, 255)), q == 0 ? 2.2 : 1.2) { DashStyle = new DashStyle(new[] { q == 0 ? 2.4 / 2.2 : 2, q == 0 ? 2.4 / 2.2 : 2 }, -t * (q == 0 ? 4 * 4.8 / 2.2 : 16)), DashCap = PenLineCap.Round, StartLineCap = PenLineCap.Round }), s);
            dc.PushTransform(new RotateTransform(3 * Math.Sin(t * 2 * Math.PI))); edge(C("#D0384C68"), 2.7); dc.DrawGeometry(o("#FFFFFF"), null, Poly(0, 0, 20, 8.6, 11.2, 11.4)); dc.DrawGeometry(o("#BCD0EA"), null, Poly(0, 0, 11.2, 11.4, 8.4, 20.2)); dc.DrawGeometry(o("#8AA5C8"), null, Poly(0, 0, 11.2, 11.4, 8.9, 14.2)); edge(Color.FromArgb(200, 255, 255, 255), .8); dc.Pop();
        }
        else if (style == "Blade")
        {
            var c = own ?? C("#9FD8FF"); var no = Color.FromArgb(0, 255, 255, 255); var gleam = Flow(t, main ? 45 : 24, 58, no, no, no, Color.FromArgb(250, 255, 255, 255), no); glow(c, .35 + .25 * wave); edge(C("#E60C121E"), 2.7); if (!main) { dc.DrawGeometry(Down(C("#F4F8FF"), C("#7E8CA3")), null, g); dc.PushClip(g); dc.DrawGeometry(gleam, null, g); dc.Pop(); edge(Mix(c, Colors.White, .6), .8); return; }
            dc.PushTransform(new RotateTransform(45)); dc.DrawGeometry(Fill(C("#E8F0FA")), null, Poly(0, 0, 3.4, -2, 15.6, -2, 15.6, 0)); dc.DrawGeometry(Fill(C("#93A3BB")), null, Poly(0, 0, 15.6, 0, 15.6, 2, 3.4, 2)); dc.DrawLine(Ink(Mix(c, Colors.White, .3), .7), new Point(4, 0), new Point(14.6, 0));
            dc.DrawGeometry(Fill(C("#4A3040")), null, Box(17, -1.25, 5.4, 2.5, .8)); foreach (var q in new[] { Box(15, -4.8, 2.4, 9.6, 1.2), Box(21.6, -1.8, 3.6, 3.6, 1.8) }) dc.DrawGeometry(Goo.Ice(new LinearGradientBrush(C("#FFE9A0"), C("#C07A14"), 90)), null, q); dc.Pop(); dc.PushClip(g); dc.DrawGeometry(gleam, null, g); dc.Pop(); edge(Color.FromArgb(150, 255, 255, 255), .5);
        }
        else if (style == "Windows") { edge(Colors.Black, 2.2); dc.DrawGeometry(Brushes.White, null, g); } // only in the library
        else if (style == "Dot" || style == "Crosshair" || style == "Pixel") { var c = own ?? C(style == "Dot" ? "#FFFFFF" : style == "Crosshair" ? "#3DFF9A" : "#5CE1FF"); edge(C("#E60B0D18"), 2.9); dc.DrawGeometry(Fill(c), null, g); edge(Mix(c, Colors.White, .4), .6); }
        else // Rainbow
        {
            var c = Enumerable.Range(0, 7).Select(i => own == null ? Hue(i / 7.0, .6) : Mix(own.Value, i % 2 == 0 ? Colors.White : Colors.Black, .08 * i)).ToArray(); glow(own ?? Hue(-t, .6), .55); edge(C("#C0101018"), 3.1); dc.DrawGeometry(Flow(t, 60, 40, c), null, g); edge(Colors.White, 1.3);
        }
    }
    static double Length(Geometry g)
    {
        double all = 0; foreach (var f in ((PathGeometry)g).Figures) { var p = f.StartPoint; foreach (var s in f.Segments) foreach (var q in s is PolyLineSegment ? ((PolyLineSegment)s).Points.ToArray() : new[] { ((LineSegment)s).Point }) { all += (q - p).Length; p = q; } if (f.IsClosed) all += (f.StartPoint - p).Length; }
        return all;
    }

    // The two that point with their middle.
    static void Aim(DrawingContext dc, string style, bool hand, double t, Color? own)
    {
        double wave = .5 + .5 * Math.Sin(t * 2 * Math.PI); var o = new Point();
        if (style == "Dot")
        {
            var c = own ?? Colors.White; double r = hand ? 11.5 + 1.2 * wave : 8.2 + 1.4 * wave; foreach (var w in new[] { 4.6, 3.1 }) dc.DrawEllipse(null, Ink(Color.FromArgb(92, 0, 0, 0), w), o, r, r);
            dc.DrawEllipse(hand ? Fill(Fade(c, .22)) : null, Ink(Fade(c, .95), 1.6), o, r, r); dc.DrawEllipse(Fill(Color.FromArgb(150, 0, 0, 0)), null, o, hand ? 4.5 : 4, hand ? 4.5 : 4); dc.DrawEllipse(Fill(c), null, o, hand ? 3.6 : 3.1, hand ? 3.6 : 3.1); return;
        }
        if (style == "Halo") // three lights that chase each other around a point
        {
            double r = hand ? 11.4 : 8.6; dc.DrawEllipse(hand ? Fill(Color.FromArgb(46, 255, 255, 255)) : null, Ink(Color.FromArgb(120, 6, 8, 18), 4.4), o, r, r); dc.DrawEllipse(null, Ink(Color.FromArgb(70, 255, 255, 255), .8), o, r, r);
            for (int j = 0; j < 3; j++) for (int i = 0; i < 16; i++) { double k = i / 15.0, a = (t + j / 3.0) * 2 * Math.PI + k * 1.7, b = a + .16; var c = own ?? Hue(.55 + j * .16, .66); dc.DrawLine(Ink(Fade(Mix(c, Colors.White, k * .6), k * k), 1 + 1.7 * k), new Point(r * Math.Cos(a), r * Math.Sin(a)), new Point(r * Math.Cos(b), r * Math.Sin(b))); }
            dc.DrawEllipse(Fill(Color.FromArgb(150, 0, 0, 0)), null, o, 3.5, 3.5); dc.DrawEllipse(Brushes.White, null, o, 2.5 + .3 * wave, 2.5 + .3 * wave); return;
        }
        var m = own ?? (hand ? C("#FF4D5E") : C("#3DFF9A")); double gap = hand ? 2.6 : 3.6 + .8 * wave;
        foreach (var k in new[] { 0, 1 })
        {
            Func<double, Pen> pen = w => k == 0 ? Ink(Color.FromArgb(150, 0, 0, 0), w + 1.7) : Ink(m, w); for (int i = 0; i < 4; i++) { var d = new Vector(i == 0 ? 1 : i == 1 ? -1 : 0, i == 2 ? 1 : i == 3 ? -1 : 0); dc.DrawLine(pen(1.7), o + d * gap, o + d * (gap + 6)); }
            dc.PushTransform(new RotateTransform(t * 90)); for (int i = 0; i < 4; i++) { double a = i * Math.PI / 2 + .35, b = a + .87, r = hand ? 9.6 : 12; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(r * Math.Cos(a), r * Math.Sin(a)), false, false); c.ArcTo(new Point(r * Math.Cos(b), r * Math.Sin(b)), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true); } dc.DrawGeometry(null, pen(1.4), g); } dc.Pop();
            dc.DrawEllipse(k == 0 ? Fill(Color.FromArgb(150, 0, 0, 0)) : Fill(m), null, o, k == 0 ? 1.9 : 1.1, k == 0 ? 1.9 : 1.1);
        }
    }
    static readonly Dictionary<string, string[]> mood = "Neon #FF4FD8 #7A5CFF|Aurora #38F0A8 #7B6CFF|Ember #FF7A2A #FFD040|Frost #9ADFFF|Drop #3AA5FF|Galaxy #9A63FF|Gold #FFC93C|Midnight #8FB0FF|Crosshair #3DFF9A|Pixel #5CE1FF|Opal #FFC4EA #A2E2FF|Plasma #58E6FF #9B5CFF|Hologram #46E6FF #3F7BFF|Lava #FFC04A #FF4A1F|Sunset #FFB36B #C04C9A|Ocean #4FC3FF #1560D8|Emerald #3FE0A6 #0E8A60|Carbon #FF3B4E #7A8290|Candy #FF2F55 #FFFFFF|Sakura #FF86B4 #FFD6E6|Blade #C8E6FF #7E8CA3|Halo #6FD0FF #C78BFF".Split('|').ToDictionary(x => x.Split(' ')[0], x => x.Split(' ').Skip(1).ToArray());
    // A comet that goes round, in the colours of the style: Windows is busy.
    static void Ring(DrawingContext dc, string style, Point at, double r, double t, Color? own)
    {
        string[] two; if (!mood.TryGetValue(style, out two)) two = new[] { "#FFFFFF" }; Color a = own ?? C(two[0]), b = own ?? C(two[two.Length - 1]);
        double w = r * .34; dc.DrawEllipse(null, Ink(Color.FromArgb(70, 0, 0, 0), w + 2.4), at, r, r); dc.DrawEllipse(null, Ink(Color.FromArgb(150, 14, 16, 26), w + .4), at, r, r); const int n = 30;
        for (int i = 0; i < n; i++)
        {
            double k = (double)i / n, u = (t + k * .74) * 2 * Math.PI, v = u + 2 * Math.PI * .74 / n * 1.35; if (style == "Pixel" && i % 5 > 2) continue; var c = style == "Rainbow" && own == null ? Hue(k * .8 - t, .62) : Mix(b, a, k);
            dc.DrawLine(Goo.Ice(new Pen(Fill(Fade(c, k * k * .4 + k * .6)), w * (.45 + .55 * k))), new Point(at.X + r * Math.Cos(u), at.Y + r * Math.Sin(u)), new Point(at.X + r * Math.Cos(v), at.Y + r * Math.Sin(v)));
        }
        double h = (t + .74) * 2 * Math.PI; var head = new Point(at.X + r * Math.Cos(h), at.Y + r * Math.Sin(h)); dc.DrawEllipse(Fill(Fade(a, .3)), null, head, w * .95, w * .95); dc.DrawEllipse(Fill(Mix(a, Colors.White, .55)), null, head, w * .56, w * .56);
    }

    // The old school. X is the outline, a dot the inside.
    static readonly string[] arrow = { "X", "XX", "X.X", "X..X", "X...X", "X....X", "X.....X", "X......X", "X.......X", "X........X", "X.....XXXXX", "X..X..X", "X.X X..X", "XX  X..X", "X    X..X", "     X..X", "      XX" };
    static readonly string[] hand = { "     XX", "    X..X", "    X..X", "    X..X", "    X..XXX", "    X..X..XXX", "    X..X..X..XX", " XX X..X..X..X.X", "X..XX........X.X", "X...X..........X", " X.............X", "  X............X", "  X...........X", "   X..........X", "    X........X", "    X........X", "    XXXXXXXXXX" };
    static void Pixels(DrawingContext dc, string role, double t, Color c)
    {
        var map = role == "hand" ? hand : arrow; double p = 1.2, x0 = role == "hand" ? finger.X - 6 * p : tip.X, y0 = 8; int beat = (int)(t * 16); var dark = Fill(C("#0B0D18")); var set = new GuidelineSet(); dc.PushGuidelineSet(set);
        for (int pass = 0; pass < 2; pass++) for (int y = 0; y < map.Length; y++) for (int x = 0; x < map[y].Length; x++)
        {
            if (map[y][x] == ' ') continue; var r = new Rect(x0 + x * p, y0 + y * p, p + .02, p + .02); if (pass == 0) { r.Offset(p, p); dc.DrawRectangle(Fill(Color.FromArgb(70, 0, 0, 0)), null, r); continue; }
            int band = (x + y + 32 - beat) % 16; dc.DrawRectangle(map[y][x] == 'X' ? dark : Fill(band < 2 ? Colors.White : band < 5 ? Mix(c, Colors.White, .45) : y > map.Length * .6 ? Mix(c, Colors.Black, .18) : c), null, r); // a gleam goes over it in steps
        }
        dc.Pop();
    }
}
