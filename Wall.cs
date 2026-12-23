using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public class WallLook // how one wallpaper is set up; each remembers its own
{
    public string Colours { get; set; } // "#A,#B,#C": deep, main, light; "" for its own
    public double Speed { get; set; } public double Size { get; set; } public double Mouse { get; set; } public double Bright { get; set; } public double Grain { get; set; } public double Blur { get; set; } // percent
    public bool Music { get; set; } public bool Day { get; set; } // Day: the sky follows the clock
    public string Photo { get; set; } // a file in Settings.Dir, "" for none
    public WallLook() { Colours = Photo = ""; Speed = Size = Bright = 100; Mouse = 70; Day = true; }
    static double In(double v, double lo, double hi) { return double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v)); }
    public void Fix() { if (Wall.Rgb(Colours) == null) Colours = ""; Photo = Path.GetFileName(Photo ?? ""); Speed = In(Speed, 0, 300); Size = In(Size, 50, 200); Mouse = In(Mouse, 0, 100); Bright = In(Bright, 30, 140); Grain = In(Grain, 0, 100); Blur = In(Blur, 0, 100); }
}

// Live wallpapers: a window of our own between the icons of the desktop and the user's wallpaper, which stays as it is and is back the moment we are gone.
// Two threads: one keeps the windows and always listens, because they live inside Explorer's; the other draws. Neither is the bar's, which never waits for a wallpaper.
public static class Wall
{
    public const int Numbers = 60; // what a picture is worked out from; the order is the one in Wall.hlsl
    public sealed class Kind { public string Name, Scene, Own; public double Fine; public bool Photo; } // Fine: how many of the screen's dots it needs to look sharp
    static Kind K(string name, string scene, string own, double fine, bool photo = false) { return new Kind { Name = name, Scene = scene, Own = own, Fine = fine, Photo = photo }; }
    public static readonly Kind[] Kinds = {
        K("Silk", "Silk", "#0B0F2A,#3B4FD8,#BFD0FF", .7), K("Liquid metal", "Mercury", "#08090C,#6E7788,#F4F7FF", .8), K("Liquid glass", "Glass", "#1B1147,#5B3FE0,#FF9BD2", 1), K("Aurora", "Aurora", "#0A1230,#2BE3A2,#9B6BFF", .8),
        K("Black hole", "Hole", "#0B0A14,#FF7A2E,#FFE7C2", 1), K("Deep space", "Nebula", "#0A0A24,#6A3FE0,#FF7FA8", 1), K("Horizon", "Hills", "#24407A,#C86B7E,#FFC79A", 1), K("Moonlight", "Ocean", "#0B1A33,#2C5A8E,#CFE4FF", 1),
        K("Rainy night", "Rain", "#101A33,#FF7A3C,#FFD08A", 1, true), K("Neon drive", "Neon", "#1A0B3A,#F0309E,#4FE6FF", 1), K("Light threads", "Threads", "#070A18,#3D6BFF,#9FF3FF", 1), K("Lava", "Lava", "#2A0618,#FF3D2E,#FFC24B", .8),
        K("Ink", "Ink", "#F2EFE9,#1C2A5E,#E0567A", .7), K("Gradient", "Mesh", "#1A1036,#FF5C8A,#FFC56B", .4), K("Contours", "Contours", "#0B1220,#2C5E8C,#9AE6FF", 1), K("Dots", "Dots", "#0B0C10,#5566FF,#E8ECFF", 1),
        K("Your photo", "Picture", "#12325A,#2F8FC4,#CFF3FF", 1, true) };
    public static readonly string[] Palettes = { "Midnight|#0B0F2A,#3B4FD8,#BFD0FF", "Ocean|#04202E,#0E7FA8,#9FF0E6", "Aurora|#07162B,#1FD39A,#A98BFF", "Forest|#0C1A14,#2F7D55,#D8F2B0", "Sunset|#2A1040,#F2496B,#FFC06A", "Ember|#1A0808,#E8421F,#FFC24B", "Candy|#2B1055,#FF5CA8,#8AF0FF", "Orchid|#1C0B33,#8A3FFC,#FFB3E6", "Gold|#120D05,#A8732A,#FFE9B8", "Ice|#0E1C2C,#5EA7D8,#F2FBFF", "Rose|#2A1420,#C76B86,#FFE1D6", "Graphite|#0A0A0C,#5B606B,#F1F3F7", "Paper|#EFEBE4,#8C97AD,#33405C" };
    public static Kind Of(string name) { return Kinds.FirstOrDefault(k => k.Name == name) ?? Kinds[0]; }
    public static float[] Rgb(string three) // null when it is not three colours
    {
        var p = (three ?? "").Split(','); if (p.Length != 3) return null; var v = new float[9]; int n;
        for (int i = 0; i < 3; i++) { if (p[i].Length != 7 || p[i][0] != '#' || !int.TryParse(p[i].Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return null; v[i * 3] = (n >> 16) / 255f; v[i * 3 + 1] = (n >> 8 & 255) / 255f; v[i * 3 + 2] = (n & 255) / 255f; }
        return v;
    }

    // The sky through the day: hour, colours, how high the sun or the moon stands.
    static readonly string[] sky = { "0|#070B1E,#141C3C,#2A3558|0.6", "4.5|#0B1128,#262A52,#5A4A70|-0.1", "6|#1B2A5C,#93506F,#F0987A|-0.12", "7.5|#2C5AA0,#D99A8C,#FFD8A8|0.12", "10|#3B7CC4,#8FBFE6,#FFF3DC|0.48", "13|#2F7FD6,#86C2F0,#EAF6FF|0.66", "16.5|#3A6FB8,#9FB4DC,#FFE6BC|0.42", "18.5|#24407A,#C86B7E,#FFC79A|0.1", "20|#1B2050,#7A3F72,#E07A6A|-0.16", "21.5|#0B1128,#262A52,#4A4A78|0.14", "24|#070B1E,#141C3C,#2A3558|0.6" };
    public static float[] Sky(double hour) // nine colour numbers and the height
    {
        int i = 0; while (i < sky.Length - 2 && double.Parse(sky[i + 1].Split('|')[0], CultureInfo.InvariantCulture) <= hour) i++;
        string[] a = sky[i].Split('|'), b = sky[i + 1].Split('|'); Func<string, double> n = s => double.Parse(s, CultureInfo.InvariantCulture); double t = Goo.Clamp((hour - n(a[0])) / (n(b[0]) - n(a[0]))); float[] x = Rgb(a[1]), y = Rgb(b[1]);
        return x.Select((v, k) => (float)(v + (y[k] - v) * t)).Concat(new[] { (float)(n(a[2]) + (n(b[2]) - n(a[2])) * t) }).ToArray();
    }

    // A wallpaper with everything that was chosen for it. Never changed once made, so any thread may read it.
    public sealed class Look
    {
        public Kind K; public float[] To = new float[Numbers]; public double Speed; public float Mouse; public bool Day, Music; public string Photo; // To: where the numbers go, smoothly
        public Look(Kind k, WallLook s)
        {
            K = k; Speed = s.Speed / 100; Mouse = (float)s.Mouse / 100; Music = s.Music; Day = k.Scene == "Hills" && s.Day; string f = k.Photo && s.Photo != "" ? Path.Combine(Settings.Dir, s.Photo) : null; Photo = f != null && File.Exists(f) ? f : null;
            To[6] = (float)s.Size / 100; To[7] = (float)s.Blur / 100; To[19] = (float)s.Grain / 100; To[22] = (float)s.Bright / 100; To[23] = .12f; Colour(Rgb(s.Colours) ?? Rgb(k.Own));
        }
        void Colour(float[] c) { for (int i = 0; i < 9; i++) To[8 + i / 3 * 4 + i % 3] = c[i]; }
        public void Clock() { if (!Day) return; var c = Sky(DateTime.Now.TimeOfDay.TotalHours); Colour(c); To[23] = c[9]; }
    }

    // One picture in motion: time, the mouse, rings on the water.
    static readonly int[] smooth = { 6, 7, 8, 9, 10, 12, 13, 14, 16, 17, 18, 19, 22, 23 };
    public sealed class Actor
    {
        public readonly Look First; public Look L; public readonly float[] V = new float[Numbers]; public double T = 20; double go = 1, checkedAt = -99; float lastX, lastY; int next; bool fresh = true, was;
        public Actor(Look l) { First = L = l; }
        public bool Step(double dt, Look l, bool still, bool inside, float x, float y, bool over, bool down) // false once nothing moves any more
        {
            L = l; if (l.Day && (checkedAt < 0 || T - checkedAt > 30)) { l.Clock(); checkedAt = T; }
            float ease = fresh ? 1 : (float)(1 - Math.Exp(-dt * 8)), chase = fresh ? 1 : (float)(1 - Math.Exp(-dt * 7)); double change = 0;
            foreach (int i in smooth) { float d = l.To[i] - V[i]; V[i] = Math.Abs(d) < .0004f ? l.To[i] : V[i] + d * ease; change = Math.Max(change, Math.Abs(d)); }
            double want = still ? 0 : 1; go = Math.Abs(want - go) < .004 ? want : go + (want - go) * (1 - Math.Exp(-dt * 5)); T += dt * go * l.Speed; V[5] = (float)T;
            float push = inside ? l.Mouse : 0; if (!inside) { x = V[20]; y = V[21]; } if (V[11] < .02f) { V[20] = x; V[21] = y; } change = Math.Max(change, Math.Abs(push - V[11]) + Math.Abs(x - V[20]) + Math.Abs(y - V[21])); V[11] += (push - V[11]) * chase * .6f; V[20] += (x - V[20]) * chase; V[21] += (y - V[21]) * chase;
            float mx = x - lastX, my = y - lastY, far = (float)Math.Sqrt(mx * mx + my * my); if (fresh || !inside) { lastX = x; lastY = y; }
            else if (over && l.Mouse > 0 && !still && (down && !was || far > .11f)) { bool hit = down && !was; int o = 28 + 4 * next; next = (next + 1) % 8; V[o] = x; V[o + 1] = y; V[o + 2] = 0; V[o + 3] = hit ? 1 : .3f; lastX = x; lastY = y; }
            was = down; for (int i = 28; i < Numbers; i += 4) if (V[i + 3] > 0) { V[i + 2] += (float)dt; if (V[i + 2] > 3.2f) V[i + 3] = 0; change = 1; }
            double low = 0, high = 0; if (l.Music) { Waves.Want(); if (Waves.Playing) { for (int i = 0; i < 4; i++) { low += Waves.Level[i] / 4; high += Waves.Level[Waves.Count - 1 - i] / 4; } } }
            V[26] += (float)((low * .9 - V[26]) * (1 - Math.Exp(-dt * (low * .9 > V[26] ? 14 : 4)))); V[27] += (float)((high * .9 - V[27]) * (1 - Math.Exp(-dt * (high * .9 > V[27] ? 16 : 5))));
            fresh = false; return change > .0015 || go * l.Speed > 0 || V[26] > .01f;
        }
    }

    // What is to be seen: one picture, or two for the moment in which one turns into the other.
    public sealed class Scene
    {
        Actor now, old; double fade; public Look L { get { return now == null ? null : now.L; } } public double Fine { get { return Math.Max(now.First.K.Fine, old == null ? 0 : old.First.K.Fine); } }
        public bool Step(double dt, Look l, bool quiet, bool inside, float x, float y, bool over, bool down)
        {
            if (now == null) now = new Actor(l); else if (now.First.K != l.K || now.First.Photo != l.Photo || now.T > 3000) { old = now; now = new Actor(l); fade = 0; } // the numbers lose their finest digits after an hour: begin again
            bool moving = now.Step(dt, l, quiet, inside, x, y, over, down); if (old == null) return moving;
            old.Step(dt, old.L, quiet, inside, x, y, false, false); fade += dt / .9; if (fade >= 1) old = null; return true;
        }
        public void Draw(Shelf g, Painter.Canvas c, double w, double h, double x, double y, double per) { if (old != null) g.Draw(c, old, w, h, x, y, per); g.Draw(c, now, w, h, x, y, per, old == null ? 1 : Goo.Smooth(fade)); }
    }

    public sealed class Shelf : IDisposable // a graphics card's program with the photos it holds
    {
        sealed class Pic { public IntPtr P; public float Wide; public int Used, For; } readonly Dictionary<string, Pic> all = new Dictionary<string, Pic>(); int turn; public readonly Painter G = new Painter();
        public void Draw(Painter.Canvas c, Actor a, double w, double h, double x, double y, double per, double strength = 1)
        {
            int need = (int)Math.Ceiling(w / per); Pic p = null; if (a.First.Photo != null && (!all.TryGetValue(a.First.Photo, out p) || p.For < need)) // For: how wide a picture it was made for
            {
                if (p != null) Painter.Free(ref p.P);
                try { int pw, ph; var px = Read(a.First.Photo, Size(a.First.Photo, need, (int)Math.Ceiling(h / per)), out pw, out ph); p = new Pic { P = G.Picture(px, pw, ph), Wide = (float)pw / ph, For = need }; } catch (Exception e) { App.Log(e); p = new Pic { For = int.MaxValue }; }
                all[a.First.Photo] = p; foreach (var old in all.Where(q => q.Value.Used < turn - 8).ToList()) { Painter.Free(ref old.Value.P); all.Remove(old.Key); }
            }
            if (p != null) p.Used = ++turn; var v = a.V; v[0] = (float)w; v[1] = (float)h; v[2] = (float)x; v[3] = (float)y; v[4] = (float)per; v[24] = p != null && p.P != IntPtr.Zero ? p.Wide : 1; v[25] = p != null && p.P != IntPtr.Zero ? 1 : 0;
            G.Draw(c, a.First.K.Scene, v, p == null ? IntPtr.Zero : p.P, (float)strength);
        }
        static int Size(string file, int w, int h) // how wide the photo has to be to cover a picture of w by h
        {
            using (var s = File.OpenRead(file)) { var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; double k = Math.Max((double)w / f.PixelWidth, (double)h / f.PixelHeight) * 1.05; return k < 1 ? (int)Math.Ceiling(f.PixelWidth * k) : 0; }
        }
        static byte[] Read(string file, int wide, out int w, out int h) // no larger than it is shown
        {
            var b = new BitmapImage(); b.BeginInit(); b.DecodePixelWidth = wide; b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.IgnoreColorProfile; b.UriSource = new Uri(file); b.EndInit(); b.Freeze();
            w = b.PixelWidth; h = b.PixelHeight; var px = new byte[w * h * 4]; new FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgr32, null, 0).CopyPixels(px, w * 4, 0); return px;
        }
        public void Dispose() { foreach (var p in all.Values) Painter.Free(ref p.P); all.Clear(); G.Dispose(); }
    }

    // ---------- on the desktop ----------
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string c, string t, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr module, IntPtr p);
    [DllImport("user32", SetLastError = true)] static extern IntPtr SetParent(IntPtr h, IntPtr p);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] static extern bool ScreenToClient(IntPtr h, ref Native.POINT p);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
    [DllImport("kernel32")] static extern int WaitForMultipleObjects(int n, IntPtr[] h, bool all, int ms);
    delegate bool Each(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumWindows(Each p, IntPtr l);
    delegate bool EachMon(IntPtr m, IntPtr dc, IntPtr r, IntPtr l); [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMon p, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MONITOR { public int size; public Native.RECT all, work; public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITOR i);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MODE { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; public short v1, v2, size, extra; public int fields, x, y, turn, fixedOut; public short c1, c2, c3, c4, c5; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form; public short log; public int bits, w, h, flags, hz, i1, i2, i3, i4, i5, i6, i7, i8; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string name, int which, ref MODE m);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.RECT v, int s);

    sealed class Stage // the wallpaper of one screen
    {
        public IntPtr H, Room, By; public Rectangle R; public string Id; public double Hz; public volatile bool Covered = true; // Covered: nothing of it can be seen, so nothing is drawn. By: the window that covers all of it
        public Painter.Canvas C; public readonly Scene Now = new Scene(); public double Shown, Scale = 1, Low = 1e9, Due; public long Last; public bool Ready, Idle; public int Alpha = -1, Frames, Tries, X, Y;
    }
    static volatile Stage[] stages = new Stage[0]; static readonly object one = new object(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread brush; static volatile Dispatcher hands; static DispatcherTimer watch;
    static volatile Look look; static volatile bool wanted, still, hushed, locked, battery; static volatile int fps = 60; static volatile string detail = "Automatic"; static int failed, refused;
    public static long Drawn; // frames so far, for tests
    public static bool On { get { return wanted; } }
    public static Action Turned; // it has just come fully into sight, or gone: whoever shows a picture of it looks again. Called on our threads

    public static void Wear(Settings s) // follows the settings; nothing runs while there is no live wallpaper
    {
        if (s.Live) { look = new Look(Of(s.WallStyle), s.Paper); fps = int.Parse(s.WallFps); detail = s.WallDetail; still = !System.Windows.SystemParameters.ClientAreaAnimation; failed = refused = 0; } wanted = s.Live;
        lock (one)
            if (wanted && brush == null)
            {
                brush = new Thread(Paint) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Wallpaper" };
                new Thread(delegate()
                {
                    PerScreen(); var d = Dispatcher.CurrentDispatcher; d.UnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { App.Log(e.Exception); e.Handled = true; };
                    watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; watch.Tick += delegate { Watch(); }; watch.Start(); hands = d; d.BeginInvoke((Action)Watch); Dispatcher.Run();
                }) { IsBackground = true, Name = "Wallpaper windows" }.Start();
                brush.Start();
            }
        wake.Set(); See();
    }
    static void PerScreen() { try { SetThreadDpiAwarenessContext((IntPtr)(-4)); } catch (EntryPointNotFoundException) { } } // every screen in its own dots, as Explorer counts
    static int asked; public static void See() { var d = hands; if (d != null && Interlocked.Exchange(ref asked, 1) == 0) d.BeginInvoke((Action)Watch); } // another window came to the front: look at once what can be seen
    public static void Hush(bool yes) { if (hushed == yes) return; hushed = yes; wake.Set(); } // holds its breath while a menu is open, which then has the graphics card to itself
    public static void Locked(bool yes) { locked = yes; See(); }

    static List<Stage> Screens()
    {
        var l = new List<Stage>(); EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr p)
        {
            var i = new MONITOR { size = Marshal.SizeOf(typeof(MONITOR)) }; var d = new MODE { size = (short)Marshal.SizeOf(typeof(MODE)) }; if (!GetMonitorInfo(m, ref i)) return true;
            l.Add(new Stage { Id = i.name, R = Rectangle.FromLTRB(i.all.L, i.all.T, i.all.R, i.all.B), Hz = EnumDisplaySettings(i.name, -1, ref d) && d.hz > 23 ? d.hz : 60 }); return true;
        }, IntPtr.Zero); return l;
    }
    static IntPtr Room(out IntPtr after) // the place between the icons and the wallpaper; after: the icons, when they are in the same window
    {
        IntPtr man = Native.FindWindow("Progman", null), r, room = IntPtr.Zero; after = IntPtr.Zero; if (man == IntPtr.Zero) return man;
        SendMessageTimeout(man, 0x52C, (IntPtr)0xD, (IntPtr)1, 2, 1000, out r); // asks Explorer to set the icons apart from the wallpaper, as it does for its own slide show
        if ((after = Native.FindWindowEx(man, IntPtr.Zero, "SHELLDLL_DefView", null)) != IntPtr.Zero) return man; // Windows 11 since 24H2
        EnumWindows(delegate(IntPtr h, IntPtr l) { if (Native.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) room = Native.FindWindowEx(IntPtr.Zero, h, "WorkerW", null); return true; }, IntPtr.Zero); return room; // older ones: an empty window right behind the one with the icons
    }
    static void Place() // a few tries; then not again until something changes
    {
        if (refused < 5) try { Put(); refused = 0; } catch (Exception e) { refused++; App.Log(e); }
    }
    static void Put()
    {
        IntPtr after, room = Room(out after); if (room == IntPtr.Zero) return; // Explorer is not there yet; we look again soon
        var have = stages; var list = new List<Stage>();
        foreach (var s in Screens())
        {
            var old = have.FirstOrDefault(q => q.Id == s.Id && q.R == s.R && q.Room == room && IsWindow(q.H)); if (old != null) { old.Hz = s.Hz; list.Add(old); continue; }
            var at = new Native.POINT { X = s.R.X, Y = s.R.Y }; ScreenToClient(room, ref at); s.Room = room; s.X = at.X; s.Y = at.Y;
            s.H = CreateWindowEx(0x08280020, "Static", "", unchecked((int)0x88000000), at.X, at.Y, s.R.Width, s.R.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); // layered, lets the mouse through, never active, disabled
            Native.SetWindowLong(s.H, -16, 0x4C000000); if (SetParent(s.H, room) == IntPtr.Zero) { DestroyWindow(s.H); throw new System.ComponentModel.Win32Exception(); } Native.SetLayeredWindowAttributes(s.H, 0, 0, 2); // Windows does not let us make a see-through child in one go
            Native.SetWindowPos(s.H, after, at.X, at.Y, s.R.Width, s.R.Height, 0x50); list.Add(s);
        }
        stages = list.ToArray(); wake.Set(); // the brush lets go of the others
    }
    static void Watch()
    {
        Interlocked.Exchange(ref asked, 0); if (!wanted) return; var l = stages; if (l.Length == 0 || l.Any(s => !IsWindow(s.H))) { Place(); l = stages; }
        battery = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline; bool all = true;
        foreach (var s in l) { bool c = locked || Hidden(s); all &= c; if (c != s.Covered) { s.Covered = c; if (!c) { wake.Set(); Tell(); } } } watch.Interval = TimeSpan.FromMilliseconds(all ? 1000 : 500);
    }
    static void Tell() { var a = Turned; if (a != null) a(); }
    public static void Changed() { var d = hands; if (d != null) d.BeginInvoke((Action)delegate { refused = 0; if (wanted) Place(); Watch(); }); } // screens or Explorer
    static bool Over(IntPtr h, Rectangle r) { Native.RECT w; return (DwmGetWindowAttribute(h, 9, out w, 16) == 0 || Native.GetWindowRect(h, out w)) && w.L <= r.Left + 1 && w.T <= r.Top + 1 && w.R >= r.Right - 1 && w.B >= r.Bottom - 1; }
    static bool Solid(IntPtr h) // something one cannot see through
    {
        int cloaked; uint key, how; byte a; if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.Mine(h) || DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false; int ex = Native.GetWindowLong(h, -20);
        return (ex & 0x20) == 0 && ((ex & 0x80000) == 0 || Native.GetLayeredWindowAttributes(h, out key, out a, out how) && (how & 1) == 0 && ((how & 2) == 0 || a == 255));
    }
    const int Nx = 24, Ny = 14;
    static bool Hidden(Stage s) // looked at on a grid of points: which are still free after all windows in front?
    {
        if (s.By != IntPtr.Zero && s.By == Native.GetForegroundWindow() && Solid(s.By) && Over(s.By, s.R)) return true; s.By = IntPtr.Zero; // a game: nothing else to look at
        var free = new bool[Nx * Ny]; int left = free.Length; double dx = (double)s.R.Width / Nx, dy = (double)s.R.Height / Ny;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            Native.RECT w; if (!Solid(h) || DwmGetWindowAttribute(h, 9, out w, 16) != 0 && !Native.GetWindowRect(h, out w) || w.R <= s.R.Left || w.L >= s.R.Right || w.B <= s.R.Top || w.T >= s.R.Bottom) return true; string c = Native.Class(h); if (c == "Progman" || c == "WorkerW") return true;
            if (left == free.Length && Over(h, s.R)) { s.By = h; left = 0; return false; }
            for (int i = 0; i < free.Length; i++) if (!free[i]) { double x = s.R.Left + (i % Nx + .5) * dx, y = s.R.Top + (i / Nx + .5) * dy; if (x >= w.L && x < w.R && y >= w.T && y < w.B) { free[i] = true; left--; } }
            return left > 0;
        }, IntPtr.Zero); return left == 0;
    }

    // ---------- drawing ----------
    static bool Desk(Native.POINT p) { string c = Native.Class(WindowFromPoint(p)); return c == "SysListView32" || c == "SHELLDLL_DefView" || c == "Progman" || c == "WorkerW"; }
    static void Paint()
    {
        PerScreen(); Shelf g = null; var mine = new List<Stage>(); var clock = Stopwatch.StartNew(); var handles = new IntPtr[1 + 32]; var whose = new Stage[handles.Length]; handles[0] = wake.SafeWaitHandle.DangerousGetHandle();
        while (true)
            try
            {
                var now = stages; foreach (var s in mine.Where(q => !now.Contains(q)).ToList()) { mine.Remove(s); Drop(g, s); }
                if (!wanted && mine.All(s => s.Shown <= 0 || s.Covered || s.C == null))
                    lock (one) if (!wanted) { foreach (var s in mine) Drop(g, s); mine.Clear(); stages = new Stage[0]; if (g != null) g.Dispose(); var d = hands; hands = null; if (d != null) d.BeginInvokeShutdown(DispatcherPriority.Background); lock (strips) { strips.Clear(); waste.Clear(); } brush = null; return; }
                foreach (var s in now) if (!mine.Contains(s)) mine.Add(s); lock (strips) { foreach (var p in waste) if (p.C != null) p.C.Dispose(); waste.Clear(); }
                int n = 1, wait = -1; double t = clock.Elapsed.TotalSeconds;
                foreach (var s in mine)
                {
                    if (s.Covered) { s.Last = 0; s.Idle = false; continue; }
                    if (g == null) g = new Shelf(); if (s.C == null) s.C = g.G.Window(s.H, s.R.Width, s.R.Height);
                    if (s.Idle && !Stirs(s)) { wait = Soon(wait, 40); continue; }
                    if (s.Due > t) wait = Soon(wait, (int)Math.Ceiling((s.Due - t) * 1000)); else if (s.Ready) { s.Ready = false; Frame(g, s, t); failed = 0; }
                    if (!s.Ready && s.Due <= clock.Elapsed.TotalSeconds && n < handles.Length) { whose[n] = s; handles[n++] = s.C.Wait; wait = Soon(wait, 500); }
                }
                int r = WaitForMultipleObjects(n, handles, false, wait); if (r > 0 && r < n) whose[r].Ready = true; if (r == 258 && wait >= 500 && !wanted) foreach (var s in mine) s.Shown = 0; // no screen takes our pictures any more: end without fading
            }
            catch (Exception e) // the driver was restarted, or Explorer took our window with it: start afresh, but not for ever
            {
                App.Log(e); foreach (var s in mine) Drop(g, s, false); mine.Clear(); if (g != null) try { g.Dispose(); } catch (Exception) { } g = null; foreach (var s in stages) { s.C = null; s.Ready = s.Idle = false; } lock (strips) foreach (var p in strips.Values) p.C = null;
                if (++failed > 5) { lock (one) { wanted = false; var d = hands; hands = null; if (d != null) d.BeginInvokeShutdown(DispatcherPriority.Background); stages = new Stage[0]; brush = null; } return; } Thread.Sleep(700); Changed();
            }
    }
    static bool New(Stage s) { lock (strips) return strips.Values.Any(p => p.Fresh && p.Screen == s.Id); }
    static int Soon(int a, int b) { return a < 0 ? b : Math.Min(a, b); }
    static void Drop(Shelf g, Stage s, bool window = true) { if (s.C != null) { s.C.Dispose(); s.C = null; if (g != null) g.G.Rest(); } var d = hands; if (window && d != null) d.BeginInvoke((Action)delegate { DestroyWindow(s.H); }); } // only the thread that made a window can take it away
    static Native.POINT seen; static bool Stirs(Stage s) { Native.POINT p; Native.GetCursorPos(out p); bool moved = p.X != seen.X || p.Y != seen.Y; if (moved || s.Now.L != look || !(still || hushed) || (s.Alpha == 255) != wanted || New(s)) { s.Idle = false; return true; } return false; }

    static void Frame(Shelf g, Stage s, double t)
    {
        long tick = Stopwatch.GetTimestamp(); int every = Math.Max(1, (int)Math.Round(s.Hz / (battery ? Math.Min(30, fps) : fps))); double beat = every / s.Hz, gone = s.Last == 0 ? beat : (tick - s.Last) / (double)Stopwatch.Frequency; s.Last = tick;
        double dt = Math.Min(4, Math.Max(1, Math.Round(gone / beat))) * beat; // in whole frames, so that movement stays even
        Native.POINT p; Native.GetCursorPos(out p); seen = p; bool inside = s.R.Contains(p.X, p.Y), quiet = still || hushed; float x = (float)((p.X - s.R.X) * 2 - s.R.Width) / s.R.Height, y = (float)(s.R.Height - (p.Y - s.R.Y) * 2) / s.R.Height;
        bool over = inside && Desk(p), down = over && GetAsyncKeyState(1) < 0, moving = s.Now.Step(dt, look, quiet, inside, x, y, over, down);
        double to = wanted ? 1 : 0; if (s.Shown != to) { s.Shown = to > s.Shown ? Math.Min(1, s.Shown + dt / .7) : Math.Max(0, s.Shown - dt / .35); moving = true; }

        Fit(g, s); double per = (double)s.R.Width / s.C.W; Action draw = delegate { s.Now.Draw(g, s.C, s.R.Width, s.R.Height, 0, 0, per); };
        if (detail == "Automatic" && s.Frames % 45 == 40) // the quickest of four: a single slow one says more about what else the graphics card is doing
        {
            s.Low = Math.Min(s.Low, g.G.Cost(draw)); if (++s.Tries == 4) { if (s.Low < 1e9 && s.Low > beat * 450) s.Scale = Math.Max(.45, s.Scale * .82); else if (s.Low < beat * 150) s.Scale = Math.Min(1, s.Scale / .82); s.Low = 1e9; s.Tries = 0; } // half of the time there is: fewer dots; plenty left: more again
        }
        else draw();
        s.Frames++; Interlocked.Increment(ref Drawn); int r = s.C.Show(Math.Min(4, every)); if (r < 0) Marshal.ThrowExceptionForHR(r); if (r == 0x087A0001) s.Shown = to; s.Due = r == 0x087A0001 ? t + .5 : every > 4 ? t + (every - 3) / s.Hz : 0; // cannot be seen, a screen that is off for example: ask again in a while
        int alpha = (int)Math.Round(255 * Goo.Smooth(s.Shown)); if (alpha != s.Alpha) { s.Alpha = alpha; Native.SetLayeredWindowAttributes(s.H, 0, (byte)alpha, 2); if (alpha == 0 || alpha == 255) Tell(); }
        Strips(g, s, !moving); s.Idle = !moving && s.Alpha == (wanted ? 255 : 0);
    }
    static void Fit(Shelf g, Stage s) // how many dots to work out
    {
        double k = s.Now.Fine; k = detail == "Light" ? k * .6 : detail == "Sharp" ? Math.Min(1, k * 1.25) : k * s.Scale; int w = Math.Max(64, (int)Math.Round(s.R.Width * k)), h = Math.Max(36, (int)Math.Round(s.R.Height * k)); if (w != s.C.W || h != s.C.H) g.G.Use(s.C, w, h);
    }

    // ---------- for the glass of the bar: a small picture of what is behind it, again and again ----------
    sealed class Strip { public Rectangle R; public int Per; public Action<byte[], int, int> Give; public Painter.Canvas C; public byte[] Px; public volatile bool Busy; public bool Fresh = true; public int Turn; public string Screen; }
    static readonly Dictionary<object, Strip> strips = new Dictionary<object, Strip>();
    public static bool Follow(object who, string screen, Rectangle all, Rectangle r, int per, Action<byte[], int, int> give) // all: the screen as the caller counts, r: the part of it; give is called on another thread and the bytes are only lent
    {
        var s = stages.FirstOrDefault(q => screen == null ? q.R.X == 0 && q.R.Y == 0 : q.Id == screen); if (!wanted || s == null || s.Alpha != 255 || s.Covered) return false;
        double k = (double)s.R.Width / all.Width; var at = new Rectangle((int)Math.Round((r.X - all.X) * k), (int)Math.Round((r.Y - all.Y) * k), (int)Math.Round(r.Width * k), (int)Math.Round(r.Height * k));
        lock (strips) { Strip old; if (strips.TryGetValue(who, out old) && old.R == at && old.Per == per && old.Screen == s.Id) { old.Give = give; return true; } if (old != null) waste.Add(old); strips[who] = new Strip { R = at, Per = per, Give = give, Screen = s.Id }; } wake.Set(); return true;
    }
    static readonly List<Strip> waste = new List<Strip>(); // the brush clears these away
    public static void Unfollow(object who) { lock (strips) { Strip s; if (strips.TryGetValue(who, out s)) { strips.Remove(who); waste.Add(s); } } }
    static void Strips(Shelf g, Stage s, bool last)
    {
        Strip[] l; lock (strips) l = strips.Values.Where(p => p.Screen == s.Id).ToArray();
        foreach (var one1 in l)
        {
            var p = one1; if (p.Busy || !last && !p.Fresh && ++p.Turn * 60 < fps * 2) continue; p.Turn = 0; int w = Math.Max(8, p.R.Width / p.Per), h = Math.Max(4, p.R.Height / p.Per); if (p.C == null) { p.C = g.G.Paper(w, h); p.Px = new byte[w * h * 4]; }
            s.Now.Draw(g, p.C, s.R.Width, s.R.Height, p.R.X, p.R.Y, p.Per);
            if (!g.G.Read(p.C, p.Px, last || p.Fresh)) continue; p.Fresh = false; p.Busy = true; ThreadPool.QueueUserWorkItem(delegate { try { p.Give(p.Px, w, h); } catch (Exception e) { App.Log(e); } finally { p.Busy = false; } });
        }
    }
}
