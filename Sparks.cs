using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Hears the mouse without standing in its way: Windows tells us afterwards what it did, while the pointer has long moved. Nothing waits for us.
public static class Feel
{
    [StructLayout(LayoutKind.Sequential)] struct DEVICE { public ushort page, usage; public int flags; public IntPtr target; }
    [DllImport("user32", SetLastError = true)] static extern bool RegisterRawInputDevices(DEVICE[] d, int n, int size);
    [DllImport("user32")] static extern int GetRawInputBuffer(IntPtr to, ref int size, int head);
    [DllImport("user32")] static extern int MsgWaitForMultipleObjectsEx(int n, IntPtr[] h, int ms, int what, int how);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public int m; public IntPtr w, l; public int t, x, y; }
    [DllImport("user32")] static extern bool PeekMessage(out MSG m, IntPtr h, int from, int to, int how);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr a, string name, int how, int access);
    [DllImport("kernel32")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr a, IntPtr b, bool resume);
    [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [StructLayout(LayoutKind.Sequential)] struct CURSOR { public int size, flags; public IntPtr c; public Native.POINT at; }
    [DllImport("user32")] static extern bool GetCursorInfo(ref CURSOR c);
    public static bool Seen(out Native.POINT p) { var c = new CURSOR { size = Marshal.SizeOf(typeof(CURSOR)) }; bool ok = GetCursorInfo(ref c); p = c.at; return ok && (c.flags & 1) != 0; } // where the pointer is, and whether it can be seen at all

    static Thread ear; static readonly AutoResetEvent news = new AutoResetEvent(false); static volatile bool wanted, calm; static readonly object one = new object();
    public static void Wear(Settings s) // follows the settings; nothing runs when nothing is wanted
    {
        Taps.Wear(s); wanted = Sparks.Wear(s) || Taps.On;
        lock (one) if (wanted && ear == null) { ear = new Thread(Listen) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Mouse" }; ear.Start(); }
        news.Set();
    }
    public static void Calm(bool yes) { if (calm == yes) return; calm = yes; Sparks.Calm(yes); news.Set(); } // a game fills the screen: hear nothing, draw nothing

    static void Listen()
    {
        var target = new System.Windows.Forms.NativeWindow(); target.CreateHandle(new System.Windows.Forms.CreateParams { Parent = (IntPtr)(-3) }); // a window nobody sees, only for messages
        IntPtr room = Marshal.AllocHGlobal(48 * 128), pause = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x1F0003); var wake = new[] { news.SafeWaitHandle.DangerousGetHandle() }; bool open = false;
        while (true)
            try
            {
                bool want = wanted && !calm;
                if (want != open) { open = want; RegisterRawInputDevices(new[] { new DEVICE { page = 1, usage = 2, flags = want ? 0x100 : 1, target = want ? target.Handle : IntPtr.Zero } }, 1, Marshal.SizeOf(typeof(DEVICE))); }
                MsgWaitForMultipleObjectsEx(1, wake, -1, open ? 0x400 : 0, 4);
                if (!open) continue;
                bool moved = Drain(room); if (!moved) continue;
                Sparks.Stir(); long due = -25000; // a mouse can report 8000 times a second: take a few of them together
                if (pause == IntPtr.Zero || !SetWaitableTimer(pause, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) Thread.Sleep(1); else WaitForSingleObject(pause, 20);
            }
            catch (Exception e) { App.Log(e); Thread.Sleep(1000); }
    }
    static bool Drain(IntPtr room)
    {
        bool moved = false;
        for (int round = 0; round < 64; round++)
        {
            int size = 48 * 128, n = GetRawInputBuffer(room, ref size, 24); if (n <= 0) break; var p = room;
            for (int i = 0; i < n; i++)
            {
                if (Marshal.ReadInt32(p) == 0)
                {
                    int what = Marshal.ReadInt16(p, 28) & 0xFFFF; moved |= Marshal.ReadInt32(p, 36) != 0 || Marshal.ReadInt32(p, 40) != 0; // the header has 24 bytes, then flags, buttons, movement
                    if ((what & 0x155) != 0) { Native.POINT at; if (Seen(out at)) { Taps.Down(); Sparks.Hit(at); } } else if ((what & 0x2AA) != 0) { Native.POINT at; if (Seen(out at)) Taps.Up(); }
                }
                p = (IntPtr)((p.ToInt64() + Marshal.ReadInt32(p, 4) + 7) & ~7L);
            }
        }
        MSG m; PeekMessage(out m, IntPtr.Zero, 0xFF, 0xFF, 0); // reading them all at once does not tell Windows that the queue is empty: without this the wait above returns at once, over and over, and keeps a whole core busy
        return moved;
    }
}

// The stage for trails and click effects: a clear window over the screen the pointer is on, that lets every click through.
// It draws on a thread of its own, only while there is something to see, and is taken away when the mouse rests.
public static class Sparks
{
    public static readonly string[] Trails = { "Comet", "Neon", "Rainbow", "Silk", "Liquid", "Stardust", "Fire", "Electric", "Bubbles", "Snow", "Hearts", "Pixel", "Off" }, Clicks = { "Ripple", "Pulse", "Splash", "Spark", "Firework", "Bubble pop", "Stars", "Confetti", "Hearts", "Vortex", "Pixel", "Off" };
    [StructLayout(LayoutKind.Sequential)] struct MONITOR { public int size; public Native.RECT all, work; public int flags; }
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(Native.POINT p, int how);
    [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr m, ref MONITOR i);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm")] static extern uint timeEndPeriod(uint ms);

    public static volatile bool On; static volatile bool calm, awake, trails;
    static Dispatcher own; static HwndSource stage; static Surface paper; static Spray spray; static Native.RECT on; static bool shown, moving; static double dpi = 1, last, still, high, frame = .006; static DispatcherTimer rest; static IntPtr hwnd;

    public static bool Wear(Settings s) // whether there is anything to show
    {
        string trail = s.Trail, click = s.Click, colour = s.FxColour; double t = s.TrailSize / 100, c = s.ClickSize / 100; bool any = s.Cursor && SystemParameters.ClientAreaAnimation && (trail != "Off" || click != "Off"); // not when Windows was asked for less movement
        if (own == null) { if (!any) return false; Start(); }
        own.BeginInvoke((Action)delegate { spray = new Spray(trail, click, colour, t, c); if (any) spray.Warm(); else if (stage != null) Clear(); On = any; trails = any && trail != "Off"; }); return any;
    }
    static void Start()
    {
        var up = new ManualResetEvent(false);
        var t = new Thread(delegate()
        {
            own = Dispatcher.CurrentDispatcher; own.UnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { App.Log(e.Exception); e.Handled = true; Clear(); };
            rest = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) }; rest.Tick += delegate { rest.Stop(); if (!moving) Away(); }; up.Set(); Dispatcher.Run();
        }) { IsBackground = true, Name = "Effects", Priority = ThreadPriority.AboveNormal };
        t.SetApartmentState(ApartmentState.STA); t.Start(); up.WaitOne();
    }
    static void Build()
    {
        if (stage != null) return;
        stage = new HwndSource(new HwndSourceParameters("Electron effects") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08080088, PositionX = 0, PositionY = 0, Width = 1, Height = 1 });
        hwnd = stage.Handle; stage.CompositionTarget.BackgroundColor = Colors.Transparent; Native.SeeThrough(hwnd, true); dpi = stage.CompositionTarget.TransformToDevice.M11; stage.RootVisual = paper = new Surface(); on = new Native.RECT();
    }

    // From the thread that hears the mouse.
    public static void Stir() { Native.POINT p; if (!trails || calm || awake || !Feel.Seen(out p)) return; awake = true; own.BeginInvoke((Action)Wake); }
    public static void Hit(Native.POINT at) { if (!On || calm) return; awake = true; own.BeginInvoke(DispatcherPriority.Send, (Action)delegate { Wake(); high = Math.Max(high, .15); if (moving) spray.Hit((at.X - on.L) / dpi, (at.Y - on.T) / dpi); }); }
    public static void Calm(bool yes) { calm = yes; if (own != null && yes) own.BeginInvoke((Action)delegate { if (calm && stage != null) Clear(); }); }
    public static void Unseen(bool yes) { if (shown) Native.SetWindowDisplayAffinity(hwnd, yes ? 0x11u : 0u); } // not in the pictures the glass is made of

    static bool Follow(Native.POINT p) // the screen the pointer is on
    {
        if (shown && p.X >= on.L && p.X < on.R && p.Y >= on.T && p.Y < on.B) return true;
        var m = new MONITOR { size = Marshal.SizeOf(typeof(MONITOR)) }; if (!GetMonitorInfo(MonitorFromPoint(p, 2), ref m)) return false;
        spray.Clear(); on = m.all; Native.SetWindowPos(hwnd, (IntPtr)(-1), on.L, on.T, on.R - on.L, on.B - on.T - 1, 0x10); return true; // a line short: Windows takes a window as big as the screen for a game and keeps its messages back
    }
    static void Wake()
    {
        if (moving) return; if (!On || calm) { awake = false; return; }
        Build(); Native.POINT p; Feel.Seen(out p); if (!shown) on = new Native.RECT(); if (!Follow(p)) { awake = false; return; }
        if (!shown) { shown = true; Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x53); } // on top, without taking the focus
        rest.Stop(); moving = true; last = -1; still = 0; high = 1; timeBeginPeriod(1); CompositionTarget.Rendering += Frame;
    }
    static void Frame(object o, EventArgs e)
    {
        double now = ((RenderingEventArgs)e).RenderingTime.TotalSeconds, dt = last < 0 ? .004 : now - last; if (dt <= 0) return; last = now;
        if ((high += dt) > .2) { high = 0; Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x413); } // a click brings other windows that stay on top, our menus too, above this one
        Native.POINT p; bool seen = Feel.Seen(out p); if (!Follow(p)) return;
        frame += (Math.Min(.02, dt) - frame) * .06; spray.Lead = Math.Min(.03, 2.2 * frame); // it takes about two frames until a picture is on the screen; the pointer itself is not that late
        if (seen && trails) spray.Move((p.X - on.L) / dpi, (p.Y - on.T) / dpi, dt); bool busy = spray.Step(Math.Min(.05, dt)); paper.Paint(spray.Draw);
        still = busy ? 0 : still + dt; if (still > .05) Stop(); // one empty frame has been shown by then
    }
    static void Stop() { if (!moving) return; moving = false; awake = false; CompositionTarget.Rendering -= Frame; timeEndPeriod(1); rest.Start(); }
    static void Clear() { spray.Clear(); if (paper != null) paper.Paint(delegate { }); Stop(); Away(); }
    static void Away() { rest.Stop(); awake = false; if (!shown) return; shown = false; ShowWindow(hwnd, 0); }
}

// Trails and click effects themselves; the library in the settings shows them with the same code.
public class Spray
{
    struct Spot { public double X, Y, T; }
    struct Bit { public double X, Y, VX, VY, Age, Life, Size, Turn, Spin; public int Look, Tint; }
    struct Ring { public double X, Y, Age, Life, From, To, Thick; public int Tint; public bool Full; }
    const int Most = 200, Levels = 12; // particles at a time, steps of fading
    readonly string trail, click; readonly double size, big; readonly Color[] own, hit; readonly Random rnd = new Random(7);
    readonly List<Spot> path = new List<Spot>(); readonly Bit[] bits = new Bit[Most]; readonly List<Ring> rings = new List<Ring>(); int n; double clock, run; Point at; bool known; Vector speed; public double Lead; // Lead: by how much time the picture comes later than the pointer; the front of a trail is drawn where the pointer will be by then
    readonly Dictionary<int, ImageSource[]> art = new Dictionary<int, ImageSource[]>(); // by look and colour, from faint to full
    readonly int trailLook;

    public Spray(string trail, string click, string colour, double size, double big)
    {
        this.trail = trail; this.click = click; this.size = size; this.big = big; bool mine = !string.IsNullOrEmpty(colour);
        Func<string, Color[]> all = s => s.Split(' ').Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray(); Color m = mine ? (Color)ColorConverter.ConvertFromString(colour) : Colors.White; Color[] shades = { Pointer.Mix(m, Colors.White, .55), m, Pointer.Mix(m, Colors.White, .25), Pointer.Mix(m, Colors.Black, .18), Pointer.Mix(m, Colors.White, .8), Pointer.Mix(m, Colors.Black, .35) };
        own = mine ? shades : all(trail == "Neon" ? "#FFFFFF #FF3FD0 #B04CFF #7A5CFF" : trail == "Silk" ? "#FF9AD5 #9A7BFF #5AC8FF #FFFFFF" : trail == "Liquid" ? "#EAF6FF #58B4FF #A7DBFF #2B7FE0" : trail == "Stardust" ? "#FFD75E #7FC1FF #FFFFFF #FF9ADF" : trail == "Fire" ? "#FFF6C8 #FFD23C #FF8A1E #F0431A #A0201A #5A2A2A" : trail == "Electric" ? "#FFFFFF #6FD0FF #3C8CFF #A8E4FF" : trail == "Bubbles" ? "#74C8FF #B79BFF #6FE8C4 #FFA8DA" : trail == "Snow" ? "#BFE4FF #DDF1FF #8CCBFF #FFFFFF" : trail == "Hearts" ? "#FF5C8A #FF86B0 #FF3D6E #FFB3CC" : trail == "Pixel" ? "#5CE1FF #FF6BD6 #FFE45C #7CFF8A" : "#FFFFFF #7FB2FF #4F7DFF #3A5BFF");
        hit = mine ? shades : all(click == "Splash" ? "#EAF6FF #58B4FF #A7DBFF #2B7FE0" : click == "Spark" ? "#FFFFFF #FFD45C #FFB02E #FFF2C0" : click == "Firework" ? "#FFE45C #FF6B8B #6BD5FF #9B8CFF #8CFFB0 #FFFFFF" : click == "Bubble pop" ? "#8FD2FF #B79BFF #6FE8C4 #FFA8DA" : click == "Stars" ? "#FFD54A #FFF0B0 #FFB52E #FFE27A" : click == "Confetti" ? "#FF5C7A #FFC93C #4CD98A #4CA8FF #B06CFF #FFFFFF" : click == "Hearts" ? "#FF5C8A #FF86B0 #FF3D6E #FFB3CC" : click == "Vortex" ? "#C8A8FF #8A5CFF #5CC8FF #FFFFFF" : click == "Pixel" ? "#5CE1FF #FF6BD6 #FFE45C #7CFF8A" : "#FFFFFF #8FC0FF #5C9CFF #D6E6FF");
        trailLook = Array.IndexOf(new[] { "Fire", "Stardust", "Bubbles", "Snow", "Pixel", "Hearts", "Liquid" }, trail); // the picture its particles have; none for the lines
    }
    public void Clear() { path.Clear(); rings.Clear(); n = 0; known = false; run = 0; speed = new Vector(); }

    // ---------- what happens ----------
    double R(double a, double b) { return a + (b - a) * rnd.NextDouble(); }
    void Add(double x, double y, double vx, double vy, double life, double size, int look, int tint, double spin = 0)
    {
        if (n == Most) { Array.Copy(bits, 1, bits, 0, Most - 1); n--; } // the oldest makes room
        bits[n++] = new Bit { X = x, Y = y, VX = vx, VY = vy, Life = life, Size = size, Look = look, Tint = tint, Turn = spin == 0 ? 0 : R(0, 360), Spin = spin };
    }
    double Life { get { return (trail == "Silk" ? .42 : trail == "Rainbow" ? .4 : trail == "Electric" ? .24 : trail == "Liquid" ? .34 : .3) * (.7 + .3 * size); } }
    public void Move(double x, double y, double dt)
    {
        var p = new Point(x, y); if (!known) { known = true; at = p; path.Add(new Spot { X = x, Y = y, T = clock }); return; }
        var v = (p - at) / Math.Max(.001, dt); speed += (v - speed) * (1 - Math.Exp(-dt / (v.Length < speed.Length ? .003 : .012))); // quick to believe that it slows down, so the trail never runs past it
        double d = (p - at).Length; if (d < .5) return; if (path.Count > 0 && clock - path[path.Count - 1].T > .05) path.Add(new Spot { X = at.X, Y = at.Y, T = clock - dt }); // it rested until just now
        path.Add(new Spot { X = x, Y = y, T = clock });
        if (trailLook >= 0)
        {
            double gap = trail == "Fire" ? 3.6 : trail == "Stardust" ? 7 : trail == "Pixel" ? 9 : trail == "Liquid" ? 34 : trail == "Bubbles" ? 20 : trail == "Snow" ? 16 : 30, from = run; run += d; int all = Math.Min(14, (int)(run / gap)); if (all > 0) run -= (int)(run / gap) * gap;
            for (int i = 1; i <= all; i++) Drop(at + (p - at) * Goo.Clamp((i * gap - from) / d), (p - at) / Math.Max(.004, dt));
        }
        at = p;
    }
    void Drop(Point q, Vector v)
    {
        double s = size; v *= .06; int c = rnd.Next(4);
        if (trail == "Fire") Add(q.X + R(-2, 2), q.Y + R(-2, 2), v.X + R(-14, 14), v.Y - R(24, 70), R(.35, .62), R(13, 22) * s, 0, 0);
        else if (trail == "Stardust") Add(q.X + R(-5, 5) * s, q.Y + R(-5, 5) * s, v.X + R(-10, 10), v.Y + R(-6, 16), R(.45, .95), R(8, 18) * s, rnd.Next(3) == 0 ? 7 : 1, c, R(-90, 90));
        else if (trail == "Bubbles") Add(q.X + R(-4, 4), q.Y + R(-4, 4), v.X + R(-12, 12), v.Y - R(14, 44), R(.6, 1.1), R(5, 14) * s, 2, c);
        else if (trail == "Snow") Add(q.X + R(-5, 5), q.Y + R(-5, 5), v.X + R(-14, 14), v.Y + R(18, 44), R(.7, 1.25), R(7, 13) * s, 3, c, R(-120, 120));
        else if (trail == "Pixel") { double g = 5 * s; Add(Math.Round((q.X + R(-4, 4)) / g) * g, Math.Round((q.Y + R(-4, 4)) / g) * g, 0, 0, R(.25, .55), g, 4, c); }
        else if (trail == "Hearts") Add(q.X + R(-4, 4), q.Y + R(-4, 4), v.X + R(-14, 14), v.Y - R(18, 42), R(.6, 1), R(9, 15) * s, 5, c);
        else Add(q.X + R(-3, 3), q.Y + R(-3, 3), v.X * .6 + R(-10, 10), v.Y * .6 + R(-6, 18), R(.4, .7), R(4, 8) * s, 6, c);
    }
    void Wave(double x, double y, double from, double to, double life, double thick, int tint, bool full = false, double wait = 0) { rings.Add(new Ring { X = x, Y = y, From = from * big, To = to * big, Life = life, Thick = thick * big, Tint = tint, Full = full, Age = -wait }); }
    void Burst(double x, double y, int count, double slow, double fast, double life, double small, double large, int look, double spin = 0, double up = 0)
    {
        double turn = R(0, 6.28); for (int i = 0; i < count; i++) { double a = turn + (i + R(-.3, .3)) * 2 * Math.PI / count, v = R(slow, fast) * big; Add(x, y, Math.Cos(a) * v, Math.Sin(a) * v - up * big, life * R(.75, 1.1), R(small, large) * big, look, rnd.Next(hit.Length), spin == 0 ? 0 : R(-spin, spin)); }
    }
    public void Hit(double x, double y) // looks from 10 on belong to clicks
    {
        if (rings.Count > 40) rings.RemoveRange(0, 20);
        if (click == "Ripple") { Wave(x, y, 2, 34, .62, 2.6, 0); Wave(x, y, 1, 24, .62, 1.9, 1, false, .09); Wave(x, y, 1, 14, .56, 1.5, 3, false, .18); }
        else if (click == "Pulse") { Wave(x, y, 4, 24, .34, 0, 1, true); Wave(x, y, 6, 30, .42, 4.5, 0); }
        else if (click == "Splash") { Wave(x, y, 2, 22, .4, 2.4, 2); Burst(x, y, 13, 50, 150, .55, 4, 9, 16, 0, 90); }
        else if (click == "Spark") { Burst(x, y, 12, 130, 300, .32, 1.3, 2.6, 18); Wave(x, y, 1, 9, .18, 0, 0, true); }
        else if (click == "Firework") { Burst(x, y, 24, 130, 180, .85, 8, 13, 10, 0, 20); Burst(x, y, 10, 40, 100, .7, 8, 13, 11, 90, 10); Wave(x, y, 1, 13, .2, 0, 5, true); }
        else if (click == "Bubble pop") { Wave(x, y, 5, 17, .15, 1.8, 0); Burst(x, y, 9, 70, 130, .45, 3, 6, 12, 0, 14); Wave(x, y, 15, 25, .3, 1.3, 1, false, .13); }
        else if (click == "Stars") Burst(x, y, 10, 60, 145, .7, 13, 23, 11, 240, 20);
        else if (click == "Confetti") Burst(x, y, 20, 70, 230, .95, 5, 8.5, 17, 620, 120);
        else if (click == "Hearts") { for (int i = 0; i < 6; i++) Add(x + R(-6, 6) * big, y + R(-4, 4) * big, R(-46, 46) * big, R(-105, -50) * big, R(.65, 1), R(10, 18) * big, 15, rnd.Next(hit.Length)); }
        else if (click == "Vortex") { double turn = R(0, 6.28); for (int i = 0; i < 20; i++) { double a = turn + i * Math.PI / 10, r = R(26, 40) * big; Add(x, y, r, a, R(.42, .56), R(4, 8) * big, 19, rnd.Next(hit.Length)); } Wave(x, y, 1, 18, .3, 2.4, 1, false, .4); }
        else if (click == "Pixel") Burst(x, y, 14, 60, 170, .5, 5, 8, 14);
    }

    // ---------- movement ----------
    public bool Step(double dt) // false once nothing is left to see
    {
        clock += dt; for (int i = 0; i < rings.Count; i++) { var r = rings[i]; r.Age += dt; rings[i] = r; } rings.RemoveAll(r => r.Age >= r.Life);
        int keep = 0; double slow = Math.Exp(-2.6 * dt), hard = Math.Exp(-6 * dt);
        for (int i = 0; i < n; i++)
        {
            var b = bits[i]; b.Age += dt; if (b.Age >= b.Life) continue;
            if (b.Look != 19) // those that spiral in go by an angle instead
            {
                b.X += b.VX * dt; b.Y += b.VY * dt; b.Turn += b.Spin * dt; double drag = b.Look == 18 || b.Look == 14 || b.Look == 10 ? hard : slow; b.VX *= drag; b.VY *= drag;
                b.VY += (b.Look == 16 ? 620 : b.Look == 17 ? 420 : b.Look == 10 ? 130 : b.Look == 6 ? 160 : b.Look == 0 ? -60 : b.Look == 12 ? 150 : 0) * dt; if (b.Look == 2 || b.Look == 3 || b.Look == 5 || b.Look == 15) b.X += Math.Sin(b.Age * 7 + b.Size) * 14 * dt;
            }
            bits[keep++] = b;
        }
        n = keep; double old = clock - Life; int drop = 0; while (drop < path.Count - 1 && path[drop + 1].T < old) drop++; if (drop > 0) path.RemoveRange(0, drop);
        bool line = trailLook < 0 && trail != "Off" || trail == "Liquid"; if (path.Count > 0 && path[path.Count - 1].T < old) { path.Clear(); known = false; }
        return n > 0 || rings.Count > 0 || known && line && path.Count > 1 || known && path.Count > 0 && clock - path[path.Count - 1].T < .06;
    }
    public void Warm() // everything once, out of sight, so the first real one does not wait for it
    {
        Hit(0, 0); for (int i = 0; i < 30; i++) { Move(i * 20, i % 5 * 9, .008); Step(.008); if (i % 6 == 0) { var g = new DrawingGroup(); using (var dc = g.Open()) Draw(dc); } } Clear();
    }

    // ---------- pictures ----------
    ImageSource Art(int look, int tint, double k) // k 0..1: how strong
    {
        int id = look * 16 + tint; ImageSource[] all; if (!art.TryGetValue(id, out all)) art[id] = all = Make(look % 10, (look >= 10 ? hit : own)[tint]);
        return all[Math.Max(0, Math.Min(Levels - 1, (int)(k * Levels)))];
    }
    static ImageSource[] Make(int look, Color c) // drawn once at 48 by 48, then only faded: the graphics card does the rest
    {
        const int w = 48; var v = new DrawingVisual(); var mid = new Point(24, 24); Color pale = Pointer.Mix(c, Colors.White, .6);
        using (var dc = v.RenderOpen())
        {
            Func<Color, double, Brush> fade = (q, a) => Goo.Ice(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Pointer.Fade(q, a), 0), new GradientStop(Pointer.Fade(q, a * .45), .45), new GradientStop(Pointer.Fade(q, 0), 1) }));
            if (look == 0) { dc.DrawEllipse(fade(c, .85), null, mid, 24, 24); dc.DrawEllipse(fade(pale, .9), null, mid, 10, 10); }
            else if (look == 1) { dc.DrawEllipse(fade(c, .8), null, mid, 21, 21); Star(dc, mid, 23.5, .17, 4, c); Star(dc, mid, 20, .1, 4, pale); dc.DrawEllipse(Brushes.White, null, mid, 3.4, 3.4); }
            else if (look == 2) { dc.DrawEllipse(Goo.Ice(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Pointer.Fade(c, .04), 0), new GradientStop(Pointer.Fade(c, .16), .7), new GradientStop(Pointer.Fade(c, .6), 1) })), new Pen(new SolidColorBrush(Pointer.Fade(pale, .9)), 2.4), mid, 20, 20); dc.DrawEllipse(Goo.Ice(new SolidColorBrush(Pointer.Fade(Colors.White, .95))), null, new Point(17, 15), 4.6, 3.2); }
            else if (look == 3) { dc.DrawEllipse(fade(c, .35), null, mid, 22, 22); var p = new Pen(new SolidColorBrush(c), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; for (int i = 0; i < 6; i++) { double a = i * Math.PI / 3; var o = new Vector(Math.Cos(a), Math.Sin(a)); var s = new Vector(-o.Y, o.X); dc.DrawLine(p, mid, mid + o * 20); dc.DrawLine(p, mid + o * 12, mid + o * 17 + s * 5.5); dc.DrawLine(p, mid + o * 12, mid + o * 17 - s * 5.5); } }
            else if (look == 4) { dc.DrawRectangle(new SolidColorBrush(c), null, new Rect(3, 3, 42, 42)); dc.DrawRectangle(new SolidColorBrush(pale), null, new Rect(3, 3, 42, 9)); }
            else if (look == 5) { dc.DrawGeometry(new LinearGradientBrush(pale, c, 60), null, Geometry.Parse("M24,42 C10,31 4,24 4,15.5 C4,9 9,5 14.5,5 C18.6,5 22,7.3 24,11 C26,7.3 29.4,5 33.5,5 C39,5 44,9 44,15.5 C44,24 38,31 24,42 Z")); dc.DrawEllipse(new SolidColorBrush(Pointer.Fade(Colors.White, .75)), null, new Point(14, 13), 3.4, 2.6); }
            else if (look == 6) { dc.DrawEllipse(new LinearGradientBrush(pale, c, 90), new Pen(new SolidColorBrush(Pointer.Fade(Colors.White, .7)), 1.6), mid, 20, 20); dc.DrawEllipse(new SolidColorBrush(Pointer.Fade(Colors.White, .9)), null, new Point(17, 16), 4.6, 3.4); }
            else if (look == 7) dc.DrawRoundedRectangle(new LinearGradientBrush(pale, c, 40), null, new Rect(5, 13, 38, 22), 4, 4);
            else dc.DrawEllipse(fade(pale, 1), null, mid, 24, 24);
        }
        var b = new RenderTargetBitmap(w, w, 96, 96, PixelFormats.Pbgra32); b.Render(v); var px = new byte[w * w * 4]; b.CopyPixels(px, w * 4, 0); var all = new ImageSource[Levels];
        for (int l = 0; l < Levels; l++) { double k = (l + 1.0) / Levels; all[l] = Goo.Ice(BitmapSource.Create(w, w, 96, 96, PixelFormats.Pbgra32, null, px.Select(x => (byte)(x * k + .5)).ToArray(), w * 4)); }
        return all;
    }
    static void Star(DrawingContext dc, Point o, double r, double waist, int points, Color c)
    {
        var s = new StreamGeometry(); using (var g = s.Open()) for (int i = 0; i < points * 2; i++) { double a = i * Math.PI / points, q = i % 2 == 0 ? r : r * waist; var p = o + new Vector(Math.Sin(a) * q, -Math.Cos(a) * q); if (i == 0) g.BeginFigure(p, true, true); else g.LineTo(p, true, true); }
        dc.DrawGeometry(new SolidColorBrush(c), null, s);
    }

    public void Draw(DrawingContext dc)
    {
        if (path.Count > 1) Line(dc);
        for (int i = 0; i < n; i++)
        {
            var b = bits[i]; double p = b.Age / b.Life, k = 1 - p, s = b.Size; int tint = b.Tint;
            if (b.Look == 18) { double v = Math.Sqrt(b.VX * b.VX + b.VY * b.VY); if (v > 4) dc.DrawLine(Goo.Ice(new Pen(Goo.Ice(new SolidColorBrush(Pointer.Fade(hit[tint], Math.Min(1, k * 1.8)))), s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), new Point(b.X - b.VX * .045, b.Y - b.VY * .045), new Point(b.X, b.Y)); continue; }
            double x = b.X, y = b.Y, strong = Math.Min(1, k * 2.2) * Math.Min(1, p * 14 + .3);
            if (b.Look == 19) { double e = p * p, r = b.VX * (1 - e), a = b.VY + 5.2 * p + 3 * e; x += Math.Cos(a) * r; y += Math.Sin(a) * r; s *= .5 + .7 * (1 - p); strong = Math.Min(1, p * 5) * Math.Min(1, k * 6); }
            else if (b.Look == 0) { tint = Math.Min(own.Length - 1, (int)(p * own.Length)); s *= .35 + .65 * k; strong = k * .8; }
            else if (b.Look % 10 == 1) { s *= Goo.Smooth(p * 5) * (.35 + .65 * k) * (.8 + .2 * Math.Sin(b.Age * 24 + b.Size)); }
            else if (b.Look == 7) { s *= .45; strong *= .8; }
            else if (b.Look % 10 == 2) { s *= .6 + .4 * Goo.Smooth(p * 4) + (p > .9 ? (p - .9) * 5 : 0); }
            else if (b.Look % 10 == 5) s *= Goo.Smooth(p * 6) * (.75 + .25 * k);
            else if (b.Look % 10 == 6 || b.Look == 10) s *= .4 + .6 * k;
            else if (b.Look % 10 == 4) { double g = b.Look == 4 ? 1 : 3; x = Math.Round(x / g) * g; y = Math.Round(y / g) * g; strong = Math.Ceiling(strong * 4) / 4; }
            if (s < .4) continue; var img = Art(b.Look == 7 ? 0 : b.Look == 19 ? 10 : b.Look, tint, strong); double h = b.Look == 17 ? s * Math.Abs(Math.Cos(b.Age * 11 + b.Size)) + .6 : s;
            if (b.Spin == 0) dc.DrawImage(img, new Rect(x - s / 2, y - h / 2, s, h)); else { dc.PushTransform(Goo.Ice(new RotateTransform(b.Turn, x, y))); dc.DrawImage(img, new Rect(x - s / 2, y - h / 2, s, h)); dc.Pop(); }
        }
        foreach (var r in rings)
        {
            if (r.Age < 0) continue; double p = r.Age / r.Life, e = 1 - Math.Pow(1 - p, 3), a = Math.Pow(1 - p, 1.4), q = r.From + (r.To - r.From) * e; var o = new Point(r.X, r.Y);
            if (r.Full) { dc.DrawEllipse(Goo.Ice(new SolidColorBrush(Pointer.Fade(hit[r.Tint], a * .55))), null, o, q, q); continue; }
            double w = r.Thick * (.35 + .65 * (1 - p)); dc.DrawEllipse(null, Goo.Ice(new Pen(Goo.Ice(new SolidColorBrush(Pointer.Fade(hit[Math.Min(1, r.Tint + 1)], a * .22))), w * 3.4)), o, q, q); dc.DrawEllipse(null, Goo.Ice(new Pen(Goo.Ice(new SolidColorBrush(Pointer.Fade(hit[r.Tint], a * .95))), w)), o, q, q);
        }
    }

    // ---------- the lines ----------
    const int Parts = 26; readonly Point[] mid = new Point[Parts + 1]; readonly Vector[] side = new Vector[Parts + 1]; int count;
    Point When(double t) { int i = path.Count - 1; while (i > 0 && path[i - 1].T > t) i--; if (i == 0) return new Point(path[0].X, path[0].Y); var a = path[i - 1]; var b = path[i]; double k = b.T <= a.T ? 1 : Goo.Clamp((t - a.T) / (b.T - a.T)); return new Point(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k); }
    bool Trace() // the way the pointer came, from here to where the trail ends, in even steps of time
    {
        double life = Math.Min(Life, clock - path[0].T); count = 0; if (life <= 0) return false;
        for (int i = 0; i <= Parts; i++) { double ago = life * i / Parts; var p = When(clock - ago) + speed * (Lead * Math.Exp(-ago / .03)); if (count == 0 || (p - mid[count - 1]).Length > .6) mid[count++] = p; }
        if (count < 3) return false;
        for (int pass = 0; pass < 2; pass++) { var was = mid[0]; for (int i = 1; i < count - 1; i++) { var now = mid[i]; mid[i] = new Point((was.X + 2 * now.X + mid[i + 1].X) / 4, (was.Y + 2 * now.Y + mid[i + 1].Y) / 4); was = now; } } // the pointer goes in whole pixels, a trail should not
        for (int i = 0; i < count; i++) { var d = mid[Math.Min(count - 1, i + 1)] - mid[Math.Max(0, i - 1)]; double l = d.Length; side[i] = l < .01 ? new Vector(0, 1) : new Vector(-d.Y / l, d.X / l); }
        return true;
    }
    Geometry Ribbon(double part, Func<double, double> half, Func<double, double> off = null) // part: how much of its length; half: half its width along the way, 0 at the pointer to 1 at the end
    {
        int m = Math.Max(3, (int)Math.Round((count - 1) * part) + 1); m = Math.Min(m, count); var edge = new Point[m * 2 + 3]; double w0 = half(0);
        for (int i = 0; i < m; i++) { double u = (double)i / (m - 1), w = half(u); var c = mid[i] + side[i] * (off == null ? 0 : off(u)); edge[i] = c + side[i] * w; edge[m * 2 - 1 - i] = c - side[i] * w; }
        var ahead = mid[0] - mid[1]; if (ahead.Length > .01) ahead.Normalize(); var tip = mid[0] + side[0] * (off == null ? 0 : off(0)); edge[m * 2] = tip + (ahead - side[0]) * w0 * .707; edge[m * 2 + 1] = tip + ahead * w0; edge[m * 2 + 2] = tip + (ahead + side[0]) * w0 * .707; // round in front
        var s = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var g = s.Open()) { g.BeginFigure(edge[0], true, true); Goo.Curve(g, edge, true); } s.Freeze(); return s;
    }
    static Brush Ink(Color c, double a) { return Goo.Ice(new SolidColorBrush(Pointer.Fade(c, a))); }
    void Line(DrawingContext dc)
    {
        if (trailLook >= 0 && trail != "Liquid" || trail == "Off" || !Trace()) return; double w = size;
        double shown = Goo.Smooth((mid[0] - mid[count - 1]).Length / 40); w *= .35 + .65 * shown; // a small move leaves a small trail
        if (trail == "Comet")
        {
            for (int i = 0; i < 3; i++) dc.DrawGeometry(Ink(own[2], .14), null, Ribbon(1 - .16 * i, u => (9.5 - 2.2 * i) * w * (1 - u)));
            for (int i = 0; i < 6; i++) dc.DrawGeometry(Ink(Pointer.Mix(own[2], own[i > 2 ? 0 : 1], i / 5.0), .3 + .06 * i), null, Ribbon(1 - .155 * i, u => (5 - .45 * i) * w * (1 - u)));
        }
        else if (trail == "Neon")
        {
            Func<double, double> tube = u => Goo.Smooth((1 - u) * 3); for (int i = 0; i < 4; i++) dc.DrawGeometry(Ink(own[i % 2 + 1], .13), null, Ribbon(1 - .04 * i, u => (10 - 2.1 * i) * w * tube(u)));
            for (int i = 0; i < 3; i++) dc.DrawGeometry(Ink(own[1], .5), null, Ribbon(1 - .2 * i, u => 2.5 * w * tube(u))); dc.DrawGeometry(Ink(own[0], .95), null, Ribbon(.9, u => 1.1 * w * tube(u)));
        }
        else if (trail == "Rainbow")
        {
            for (int pass = 0; pass < 2; pass++) for (int i = count * 2 - 3; i >= 0; i--) // two colours from one point to the next
            {
                double u = i / 2.0 / (count - 1); var half = mid[i / 2] + (mid[i / 2 + 1] - mid[i / 2]) / 2; if (pass == 0 && i % 2 == 1) continue; var c = own.Length == 4 ? Pointer.Hue(u * .9 - clock * .7, .62) : Pointer.Mix(own[1], own[0], .5 + .5 * Math.Sin(i * .4 - clock * 9)); double t = (1 - u) * 8.4 * w + .3;
                dc.DrawLine(Goo.Ice(new Pen(Ink(c, pass == 0 ? .16 : 1), pass == 0 ? t * 2.2 : t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), pass == 0 || i % 2 == 0 ? mid[i / 2] : half, pass == 0 || i % 2 == 1 ? mid[i / 2 + 1] : half);
            }
        }
        else if (trail == "Silk")
            for (int i = 0; i < 3; i++) { double f = i * 2.1; for (int j = 0; j < 3; j++) dc.DrawGeometry(Ink(own[i], .3), null, Ribbon(1 - .2 * j, u => (3.4 - .5 * j) * w * Math.Sin(Math.PI * Math.Min(1, .16 + u * .84)) + .2, u => Math.Sin(u * 8 - clock * 9 + f) * 7 * w * u)); }
        else if (trail == "Liquid")
        {
            Func<double, double> body = u => Math.Max(0, (6.6 * (1 - u) + 1.5 * Math.Sin(u * 15 - clock * 15) * Math.Sin(Math.PI * u)) * w); dc.DrawGeometry(Ink(own[3], .22), null, Ribbon(1, u => body(u) * 1.5)); dc.DrawGeometry(Ink(own[1], .62), Goo.Ice(new Pen(Ink(own[0], .8), 1)), Ribbon(1, body)); dc.DrawGeometry(Ink(own[0], .6), null, Ribbon(.7, u => body(u) * .3, u => -body(u) * .42));
        }
        else if (trail == "Electric")
        {
            int beat = (int)(clock * 26); for (int k = 0; k < 3; k++)
            {
                var g = new StreamGeometry(); var r = new Random(beat * 3 + k); using (var c = g.Open()) { c.BeginFigure(mid[0], false, false); for (int i = 1; i < count; i++) { double u = (double)i / (count - 1); c.LineTo(mid[i] + side[i] * ((r.NextDouble() - .5) * (k == 0 ? 11 : 22) * w * Math.Sin(Math.PI * Math.Min(1, u * .8 + .1))), true, true); } } g.Freeze();
                double a = k == 0 ? 1 : .5; foreach (var q in new[] { 7.0, 3.4, 1.4 }) dc.DrawGeometry(null, Goo.Ice(new Pen(Ink(own[q > 5 ? 2 : q > 2 ? 1 : 0], a * (q > 5 ? .16 : q > 2 ? .5 : 1)), q * (k == 0 ? 1 : .55) * w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), g);
            }
        }
    }
}
