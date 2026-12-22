using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// What stands behind the bigger widgets: sound waves, volume mixer, graphics card, busiest app, screen brightness, to-do list, colour picker.

// Which app uses the processor the most, all its processes together. Windows hands over the list in one go, which takes a few milliseconds; asking every process by itself would take many times that.
public static class Hog
{
    public class App { public string Name, Path; public double Cpu, Memory; public long Time; public int Pid; }
    [DllImport("ntdll")] static extern int NtQuerySystemInformation(int what, IntPtr buf, int len, out int need);
    static Dictionary<string, long> before = new Dictionary<string, long>(); static long then; static readonly Dictionary<string, string> names = new Dictionary<string, string>(); static readonly object one = new object(); static App last; static int room = 1 << 19; static readonly int seat = Process.GetCurrentProcess().SessionId;
    static readonly HashSet<string> parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dwm.exe", "csrss.exe", "winlogon.exe", "fontdrvhost.exe", "ctfmon.exe", "sihost.exe", "taskhostw.exe" }; // Windows itself
    public static List<App> List() // of the one who is signed in; Cpu is still 0
    {
        for (; ; )
        {
            int need; IntPtr b = Marshal.AllocHGlobal(room);
            try
            {
                int r = NtQuerySystemInformation(5, b, room, out need); if (r == unchecked((int)0xC0000004)) { room = need + 65536; continue; } if (r != 0) return new List<App>();
                var all = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase); int me = seat;
                for (IntPtr p = b; ; p += Marshal.ReadInt32(p))
                {
                    int len = Marshal.ReadInt16(p, 56) / 2; IntPtr s = Marshal.ReadIntPtr(p, 64);
                    if (len > 0 && s != IntPtr.Zero && Marshal.ReadInt32(p, 100) == me)
                    {
                        string n = Marshal.PtrToStringUni(s, len); App a; if (!parts.Contains(n)) { if (!all.TryGetValue(n, out a)) all[n] = a = new App { Name = n }; a.Time += Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48); double m = Marshal.ReadInt64(p, 8); if (m >= a.Memory / 2) a.Pid = (int)Marshal.ReadIntPtr(p, 80); a.Memory += m; }
                    }
                    if (Marshal.ReadInt32(p) == 0) return all.Values.ToList();
                }
            }
            finally { Marshal.FreeHGlobal(b); }
        }
    }
    public static App Read() // null the first time: it takes two looks to see who is busy
    {
        lock (one)
        {
            long now = DateTime.UtcNow.Ticks, gap = now - then; if (gap < TimeSpan.TicksPerSecond) return last; // two bars can ask at once
            var all = List(); foreach (var a in all) { long was; if (before.TryGetValue(a.Name, out was)) a.Cpu = Math.Max(0, Math.Min(1, (double)(a.Time - was) / gap / Environment.ProcessorCount)); }
            bool first = then == 0; then = now; before = all.ToDictionary(a => a.Name, a => a.Time, StringComparer.OrdinalIgnoreCase); if (first || all.Count == 0) return null;
            last = all.OrderByDescending(a => a.Cpu + a.Memory / 2e12).First(); last.Path = Native.ExeOf(last.Pid); // when all is quiet, the one with the most memory
            string nice; if (!names.TryGetValue(last.Name, out nice)) { nice = null; try { if (last.Path != "") nice = FileVersionInfo.GetVersionInfo(last.Path).FileDescription; } catch (FileNotFoundException) { } names[last.Name] = nice = string.IsNullOrWhiteSpace(nice) ? System.IO.Path.GetFileNameWithoutExtension(last.Name) : nice.Trim(); }
            last.Name = nice; return last;
        }
    }
}

// The brightness of a screen itself, over its cable. Most screens on a desk can do it; the built-in one of a laptop cannot be reached this way.
public static class Lamp
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SCREEN { public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(Native.POINT p, int how);
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out int n);
    [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, int n, [Out] SCREEN[] all);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitors(int n, SCREEN[] all);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(IntPtr h, out uint least, out uint now, out uint most);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
    static readonly object one = new object();
    static int Ask(Native.POINT at, int set) // in percent; -1: this screen cannot do it
    {
        lock (one)
        {
            var m = MonitorFromPoint(at, 2); int n; if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n < 1) return -1;
            var all = new SCREEN[n]; if (!GetPhysicalMonitorsFromHMONITOR(m, n, all)) return -1;
            try { uint lo, now, hi; if (!GetMonitorBrightness(all[0].H, out lo, out now, out hi) || hi <= lo) return -1; if (set < 0) return (int)Math.Round(100.0 * (now - lo) / (hi - lo)); return SetMonitorBrightness(all[0].H, lo + (uint)Math.Round((hi - lo) * set / 100.0)) ? set : -1; }
            finally { DestroyPhysicalMonitors(n, all); }
        }
    }
    public static int Read(Native.POINT at) { return Ask(at, -1); }
    public static void Set(Native.POINT at, int percent) { Ask(at, percent); }
}

// What the PC is playing, as bars. It only listens while something plays, as an open sound stream keeps a PC from going to sleep; nothing is kept.
public static class Waves
{
    public const int Count = 14; const int N = 2048;
    public static readonly float[] Level = new float[Count]; public static volatile bool Playing; // Level: 0..1, written by the listener
    static long wanted; static volatile Thread ear;
    public static void Want() // said again and again by whoever shows it
    {
        Interlocked.Exchange(ref wanted, DateTime.UtcNow.Ticks); if (ear != null) return;
        ear = new Thread(delegate() { try { while (Wanted) { if (Loud()) Listen(); Thread.Sleep(120); } } catch (Exception e) { App.Log(e); Thread.Sleep(5000); } finally { Playing = false; ear = null; } }) { IsBackground = true };
        ear.Start();
    }
    static bool Wanted { get { return DateTime.UtcNow.Ticks - Interlocked.Read(ref wanted) < 5 * TimeSpan.TicksPerSecond; } }
    static bool Loud() { float v = 0; var m = Audio.Open("C02216F6-8C67-4B5B-9D00-D008E73E0064") as IMeter; return m != null && m.GetPeakValue(out v) == 0 && v > .0004; }

    static void Listen()
    {
        var c = Audio.Open("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2") as IClient; IntPtr f; object o; var g = typeof(ICapture).GUID;
        if (c == null || c.GetMixFormat(out f) != 0) return;
        int ch = Marshal.ReadInt16(f, 2), rate = Marshal.ReadInt32(f, 4), bits = Marshal.ReadInt16(f, 14); bool ok = bits == 32 && ch > 0 && c.Initialize(0, 0x20000, 2000000, 0, f, IntPtr.Zero) == 0; Marshal.FreeCoTaskMem(f);
        if (!ok || c.GetService(ref g, out o) != 0 || c.Start() != 0) { Thread.Sleep(3000); return; }
        try
        {
            var get = (ICapture)o; var ring = new float[N]; var part = new float[0]; var now = new float[N]; int at = 0; double top = 0; var quiet = Stopwatch.StartNew(); Playing = true; Wake();
            while (Wanted && quiet.Elapsed.TotalSeconds < 2.5)
            {
                Thread.Sleep(14); uint n;
                while (true)
                {
                    IntPtr p; uint how; int r = get.GetNextPacketSize(out n); if (r != 0) return; if (n == 0) break; // r: such as when the headphones are pulled out
                    if (get.GetBuffer(out p, out n, out how, IntPtr.Zero, IntPtr.Zero) != 0) return;
                    int all = (int)n * ch; bool still = (how & 2) != 0; if (part.Length < all) part = new float[all]; if (!still) Marshal.Copy(p, part, 0, all); get.ReleaseBuffer(n);
                    for (int i = 0; i < all; i += ch) { float v = still ? 0 : ch > 1 ? (part[i] + part[i + 1]) / 2 : part[i]; ring[at] = v; at = (at + 1) % N; if (v > .0004 || v < -.0004) quiet.Restart(); }
                }
                if (quiet.ElapsedMilliseconds > 90) { for (int i = 0; i < Count; i++) Level[i] = 0; continue; } // nothing arrives any more once the player stops
                for (int i = 0; i < N; i++) now[i] = ring[(at + i) % N];
                Bands(now, rate, Level, ref top);
            }
        }
        finally { Playing = false; for (int i = 0; i < Count; i++) Level[i] = 0; c.Stop(); Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(c); }
    }
    static void Wake() { var a = Application.Current; if (a != null) a.Dispatcher.BeginInvoke((Action)delegate { foreach (var d in Dock.All) d.Sound(); }); }

    public static void Bands(float[] s, int rate, float[] to, ref double top) // how strong each part of the sound is, from low to high; top: the loudest lately, so quiet music dances too
    {
        int n = s.Length; var re = new double[n]; var im = new double[n];
        for (int i = 0, j = 0; i < n; i++) { re[j] = s[i] * (.5 - .5 * Math.Cos(2 * Math.PI * i / (n - 1))); int m = n >> 1; while (m >= 1 && (j & m) != 0) { j ^= m; m >>= 1; } j |= m; }
        for (int len = 2; len <= n; len <<= 1)
        {
            double wr = Math.Cos(2 * Math.PI / len), wi = -Math.Sin(2 * Math.PI / len);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = i; k < i + len / 2; k++)
                {
                    int q = k + len / 2; double xr = re[q] * cr - im[q] * ci, xi = re[q] * ci + im[q] * cr; re[q] = re[k] - xr; im[q] = im[k] - xi; re[k] += xr; im[k] += xi;
                    double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                }
            }
        }
        var v = new double[to.Length]; double most = 0, step = (double)rate / n;
        for (int b = 0; b < v.Length; b++)
        {
            double lo = Edge(b, v.Length), hi = Edge(b + 1, v.Length); int first = Math.Max(1, (int)Math.Round(lo / step)), last = Math.Min(n / 2 - 1, Math.Max(first, (int)Math.Round(hi / step) - 1));
            for (int i = first; i <= last; i++) v[b] = Math.Max(v[b], Math.Sqrt(re[i] * re[i] + im[i] * im[i]) * 4 / n);
            v[b] *= Math.Pow(Math.Sqrt(lo * hi) / 1000, .55); most = Math.Max(most, v[b]); // high notes carry far less than low ones
        }
        top = Math.Max(Math.Max(most, top * .997), .0015);
        for (int b = 0; b < v.Length; b++) to[b] = (float)Math.Pow(v[b] / top, .62);
    }
    public static double Edge(int b, int count) { return 55 * Math.Pow(11000 / 55.0, (double)b / count); }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IMeter { [PreserveSig] int GetPeakValue(out float v); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient
    {
        [PreserveSig] int Initialize(int share, uint how, long length, long period, IntPtr format, IntPtr session);
        int a(); int b(); int c(); int d(); [PreserveSig] int GetMixFormat(out IntPtr f); int e();
        [PreserveSig] int Start(); [PreserveSig] int Stop(); int g(); int h(); [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICapture { [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint how, IntPtr at, IntPtr time); [PreserveSig] int ReleaseBuffer(uint frames); [PreserveSig] int GetNextPacketSize(out uint frames); }
}

// Load, temperature and memory of the graphics card: from Nvidia's own driver where there is one, else from Windows' counters. Only from a background thread, the first time takes a moment.
public static class Gpu
{
    public class Reading { public double Load, Used, Total; public int Temp = -1; } // Load 0..100, bytes; Temp -1 and Total 0: not known
    static readonly object gate = new object(); static int way; static IntPtr card, query, counter; static Reading last; static DateTime at; // way: 0 not tried yet, 1 Nvidia, 2 Windows, 3 neither
    public static Reading Read()
    {
        lock (gate)
        {
            if ((DateTime.UtcNow - at).TotalSeconds < .9) return last;
            at = DateTime.UtcNow; if (way == 0) way = Nvidia() ? 1 : Counters() ? 2 : 3;
            last = way == 1 ? FromNvidia() : way == 2 ? FromCounters() : null;
            return last;
        }
    }
    static bool Nvidia() { try { return nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out card) == 0; } catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; } }
    static Reading FromNvidia()
    {
        RATES u; MEM m; int t; var r = new Reading();
        if (nvmlDeviceGetUtilizationRates(card, out u) != 0) { way = 0; return null; } // the driver was updated, for example
        r.Load = u.gpu; if (nvmlDeviceGetTemperature(card, 0, out t) == 0) r.Temp = t; if (nvmlDeviceGetMemoryInfo(card, out m) == 0) { r.Used = m.used; r.Total = m.total; }
        return r;
    }
    static bool Counters() { return PdhOpenQuery(null, IntPtr.Zero, out query) == 0 && PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out counter) == 0 && PdhCollectQueryData(query) == 0; }
    static Reading FromCounters()
    {
        int size = 0, count; if (PdhCollectQueryData(query) != 0 || PdhGetFormattedCounterArray(counter, 0x200, ref size, out count, IntPtr.Zero) != unchecked((int)0x800007D2)) return null; // more data: only asked for the size
        var p = Marshal.AllocHGlobal(size); var sum = new Dictionary<string, double>();
        try
        {
            if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out count, p) != 0) return null;
            for (int i = 0; i < count; i++) // one line for each program; those on the same card belong together
            {
                string n = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * 24)); int l = n.IndexOf("luid"); n = l < 0 ? n : n.Substring(l); double was; sum.TryGetValue(n, out was);
                if (Marshal.ReadInt32(p, i * 24 + 8) <= 1) sum[n] = was + BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, i * 24 + 16));
            }
        }
        finally { Marshal.FreeHGlobal(p); }
        return new Reading { Load = sum.Count == 0 ? 0 : Math.Min(100, sum.Values.Max()) };
    }
    struct RATES { public uint gpu, memory; } struct MEM { public ulong total, free, used; }
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out RATES u);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr d, int sensor, out int t);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMemoryInfo(IntPtr d, out MEM m);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string from, IntPtr user, out IntPtr q);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr c, int how, ref int size, out int count, IntPtr items);
}

// Every program that can make a sound, with its volume and how loud it is at the moment. One thread owns all of it: these objects may not be shared.
public class Mixer
{
    public class One { public string Key, Name, Exe; public double Volume; public bool Mute; public volatile float Level; internal double want = -1; internal bool? hush; internal DateTime hands; internal List<object> parts = new List<object>(), next = new List<object>(); }
    public volatile List<One> Apps = new List<One>(); volatile bool done; readonly int me = Process.GetCurrentProcess().Id; readonly Action changed; readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    public Mixer(Action told) { changed = told; new Thread(delegate() { try { Run(); } catch (Exception e) { App.Log(e); } }) { IsBackground = true }.Start(); }
    public void Stop() { done = true; }
    public void Set(One o, double v) { lock (o) { o.Volume = o.want = v; o.hands = DateTime.UtcNow.AddSeconds(1); } } // hands: the slider is being moved, so what Windows says is already old
    public void Hush(One o, bool on) { lock (o) { o.hush = o.Mute = on; o.hands = DateTime.UtcNow.AddSeconds(1); } }
    void Run()
    {
        var none = Guid.Empty; var clock = Stopwatch.StartNew(); double next = 0;
        while (!done)
        {
            if (clock.Elapsed.TotalSeconds >= next) { next = clock.Elapsed.TotalSeconds + 1; Look(); }
            foreach (var a in Apps)
            {
                double v; bool? m; lock (a) { v = a.want; m = a.hush; a.want = -1; a.hush = null; }
                float loud = 0; foreach (var p in a.parts) { if (v >= 0) ((AppVolume.ISimple)p).SetMasterVolume((float)(v / 100), ref none); if (m != null) ((AppVolume.ISimple)p).SetMute(m.Value, ref none); float x; if (((Waves.IMeter)p).GetPeakValue(out x) == 0) loud = Math.Max(loud, x); }
                a.Level = loud;
            }
            Thread.Sleep(15);
        }
    }
    void Look()
    {
        var was = Apps; var list = new List<One>();
        foreach (var s in AppVolume.Sessions())
        {
            if (s.Item1 == me) continue; // the sound waves listen to everything
            string exe = s.Item1 == 0 ? "" : Native.ExeOf(s.Item1), name = s.Item1 == 0 ? "System sounds" : Name(exe, s.Item1), key = s.Item1 == 0 ? "system" : exe != "" ? exe.ToLowerInvariant() : name; if (name == null) continue;
            var o = list.FirstOrDefault(x => x.Key == key); if (o == null) { o = was.FirstOrDefault(x => x.Key == key) ?? new One { Key = key, Name = name, Exe = exe, Volume = -1 }; o.next = new List<object>(); list.Add(o); }
            o.next.Add(s.Item2);
        }
        bool news = list.Count != was.Count || list.Any(o => !was.Contains(o));
        foreach (var o in list)
        {
            o.parts = o.next; float v; bool m; var p = (AppVolume.ISimple)o.parts[0]; if (p.GetMasterVolume(out v) != 0 || p.GetMute(out m) != 0) continue;
            lock (o) if (DateTime.UtcNow > o.hands && (Math.Abs(o.Volume - v * 100) > .5 || o.Mute != m)) { o.Volume = v * 100; o.Mute = m; news = true; }
        }
        if (!news) return; Apps = list.OrderBy(o => o.Key == "system").ThenBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); if (!done) ui.BeginInvoke(changed);
    }
    static string Name(string exe, int pid)
    {
        try
        {
            if (exe == "") using (var p = Process.GetProcessById(pid)) return p.ProcessName;
            string d = FileVersionInfo.GetVersionInfo(exe).FileDescription; return string.IsNullOrWhiteSpace(d) ? System.IO.Path.GetFileNameWithoutExtension(exe) : d.Trim();
        }
        catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; } catch (IOException) { return System.IO.Path.GetFileNameWithoutExtension(exe); } // it has just closed
    }
}

public class MixerPanel : GlassPanel
{
    class Line { public Mixer.One App; public Slider S; public TextBlock Num; public UIElement Pic; public Surface Loud; public double Shown; }
    readonly StackPanel list = new StackPanel(); readonly WrapPanel outs = new WrapPanel { Margin = new Thickness(-3, 8, -3, -3) }; readonly List<Line> lines = new List<Line>(); readonly Mixer mix; bool syncing;
    public MixerPanel(Dock d, Settings s) : base(d, s, "Electron volume mixer", 390, 580)
    {
        Row(Body, Dock.Text("Volume mixer", 17, true, "TextBrush"), 0, Auto);
        var mute = IconBtn("\uE767", "Mute everything", null); var num = Number(); var vol = Bar("Volume of everything"); bool self = false;
        Action sync = delegate { self = true; vol.Value = Audio.Volume; num.Text = vol.Value + ""; ((TextBlock)mute.Content).Text = Audio.Muted(false) == true ? "\uE74F" : "\uE767"; self = false; };
        vol.ValueChanged += delegate { if (self) return; Audio.Volume = vol.Value; num.Text = Math.Round(vol.Value) + ""; if (Audio.Muted(false) == true) Audio.Mute(false, false); };
        mute.Click += delegate { Audio.Mute(false, Audio.Muted(false) == false); sync(); };
        Every(1, delegate { if (!vol.IsMouseCaptureWithin) sync(); });
        var v = new DockPanel(); v.Children.Add(mute); DockPanel.SetDock(num, System.Windows.Controls.Dock.Right); v.Children.Add(num); v.Children.Add(vol);
        var top = new StackPanel(); top.Children.Add(v); top.Children.Add(outs); var c = Card(top, 10); c.Margin = new Thickness(0, 10, 0, 0); Row(Body, c, 1, Auto);
        var each = Card(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, 8); each.Margin = new Thickness(0, 10, 0, 0); Row(Body, each, 2, Star);
        mix = new Mixer(Told); Closed += delegate { mix.Stop(); };
        list.Children.Add(Hint("Looking for apps that make sound...")); Bg(Audio.Outputs, Outs);
        var beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; beat.Tick += delegate { foreach (var l in lines) Dance(l); }; Closed += delegate { beat.Stop(); }; ContentRendered += delegate { beat.Start(); };
    }
    static TextBlock Hint(string t) { var h = Dock.Text(t, 13, false, "SubBrush"); h.Margin = new Thickness(6); return h; }
    static TextBlock Number() { var n = Dock.Text("", 13, true, "TextBrush"); n.Width = 34; n.TextAlignment = TextAlignment.Right; return n; }
    static Slider Bar(string name) { var s = new Slider { Minimum = 0, Maximum = 100, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(s, name); return s; }
    void Outs(List<Audio.Output> all) // where the sound comes out
    {
        outs.Children.Clear(); if (all.Count < 2) { outs.Margin = new Thickness(); return; }
        foreach (var o in all)
        {
            var one = o; int cut = one.Name.IndexOf(" ("); string kind = cut > 0 ? one.Name.Substring(0, cut) : one.Name; if (cut > 0 && all.Count(x => x.Name.StartsWith(kind + " (")) > 1) kind = one.Name.Substring(cut + 2).TrimEnd(')'); // two pairs of speakers: say whose
            var t = Dock.Text(kind, 12.5, one.Now, "TextBrush"); t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 160;
            var b = Btn(t, "Play through " + one.Name, delegate { if (!one.Now) Bg(delegate { Audio.Use(one.Id); return Audio.Outputs(); }, Outs); }, "Chip"); b.ToolTip = one.Name; b.Margin = new Thickness(3); if (one.Now) b.SetResourceReference(BackgroundProperty, "AccentSoft");
            outs.Children.Add(b);
        }
    }
    void Told()
    {
        var now = mix.Apps; syncing = true;
        if (!now.SequenceEqual(lines.Select(l => l.App))) { list.Children.Clear(); lines.Clear(); foreach (var a in now) Add(a); if (now.Count == 0) list.Children.Add(Hint("No app has made a sound yet")); }
        foreach (var l in lines) if (!l.S.IsMouseCaptureWithin) { l.S.Value = Math.Max(0, l.App.Volume); Told(l); }
        syncing = false;
    }
    void Told(Line l) { l.Num.Text = l.App.Mute ? "Off" : Math.Round(l.App.Volume) + ""; l.Pic.Opacity = l.App.Mute ? .35 : 1; l.S.Opacity = l.App.Mute ? .5 : 1; }
    void Add(Mixer.One a)
    {
        var l = new Line { App = a, Num = Number(), S = Bar("Volume of " + a.Name), Loud = new Surface { Height = 3, Margin = new Thickness(10, 1, 6, 0) } };
        FrameworkElement pic; if (a.Exe == "") { pic = Dock.Glyph("\uE770", 17); } else { var im = new Image { Width = 24, Height = 24 }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); global::Apps.IconInto(new AppEntry { Id = a.Exe, Shell = a.Exe, Name = a.Name }, im); pic = im; }
        pic.Margin = new Thickness(0); l.Pic = pic; var b = Btn(pic, "Mute " + a.Name, delegate { mix.Hush(a, !a.Mute); Told(l); }); b.Width = b.Height = 40; b.ToolTip = "Mute " + a.Name; b.VerticalAlignment = VerticalAlignment.Center;
        var name = Dock.Text(a.Name, 12.5, true, "TextBrush"); name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(10, 0, 0, 3);
        var head = new DockPanel(); DockPanel.SetDock(l.Num, System.Windows.Controls.Dock.Right); head.Children.Add(l.Num); head.Children.Add(name);
        var col = new StackPanel(); col.Children.Add(head); col.Children.Add(l.S); col.Children.Add(l.Loud); var row = new DockPanel { Margin = new Thickness(0, 5, 0, 7) }; row.Children.Add(b); row.Children.Add(col);
        l.S.ValueChanged += delegate { if (syncing) return; mix.Set(a, l.S.Value); if (a.Mute) mix.Hush(a, false); Told(l); };
        lines.Add(l); list.Children.Add(row);
    }
    void Dance(Line l) // how loud it is right now
    {
        double to = Math.Pow(l.App.Mute ? 0 : l.App.Level, .6), was = l.Shown, w = l.Loud.ActualWidth; l.Shown += (to - was) * (to > was ? .45 : .1); if (l.Shown < .004) l.Shown = 0; if (l.Shown == was || w < 4) return;
        l.Loud.Paint(dc => { if (l.Shown > 0) dc.DrawRoundedRectangle((Brush)Application.Current.Resources["AccentBrush"], null, new Rect(0, 0, Math.Max(3, w * l.Shown), 3), 1.5, 1.5); });
    }
}

public class Todo { public string Text { get; set; } public bool Done { get; set; } }

public class TodoPanel : GlassPanel
{
    readonly StackPanel list = new StackPanel(); readonly TextBlock left = Dock.Text("", 12.5, false, "SubBrush"); readonly Button clear;
    public TodoPanel(Dock d, Settings s) : base(d, s, "Electron to-do list", 350, 430)
    {
        var head = new DockPanel(); left.VerticalAlignment = VerticalAlignment.Bottom; left.Margin = new Thickness(0, 0, 2, 1); DockPanel.SetDock(left, System.Windows.Controls.Dock.Right); head.Children.Add(left); head.Children.Add(Dock.Text("To-do", 17, true, "TextBrush")); Row(Body, head, 0, Auto);
        UIElement view; var t = Input("Add something to do", 14, out view); t.MaxLength = 200; var add = IconBtn("\uE710", "Add", null); var line = new DockPanel(); DockPanel.SetDock(add, System.Windows.Controls.Dock.Right); line.Children.Add(add); line.Children.Add(view);
        var c = Card(line, 6); c.Padding = new Thickness(12, 5, 5, 5); c.Margin = new Thickness(0, 10, 0, 0); Row(Body, c, 1, Auto);
        Action put = delegate { string x = t.Text.Trim(); if (x == "") return; var i = new Todo { Text = x }; S.Todos.Insert(0, i); t.Text = ""; var r = Item(i); list.Children.Insert(0, r); Unfold(r); Count(); };
        add.Click += delegate { put(); t.Focus(); }; t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { put(); e.Handled = true; } };
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 10, 0, 0) }; Row(Body, scroll, 2, Star);
        clear = Btn("Remove what is done", "Remove what is done", delegate { foreach (var r in list.Children.OfType<FrameworkElement>().Where(x => ((Todo)x.Tag).Done).ToList()) Remove(r); }); Row(Body, clear, 3, Auto);
        foreach (var i in S.Todos) list.Children.Add(Item(i)); Count(false); ContentRendered += delegate { t.Focus(); };
    }
    void Count(bool save = true)
    {
        int open = S.Todos.Count(x => !x.Done); left.Text = S.Todos.Count == 0 ? "" : open == 0 ? "All done" : open + " left"; clear.Visibility = S.Todos.Any(x => x.Done) ? Visibility.Visible : Visibility.Collapsed;
        if (save) { D.Save(); D.Fresh("todo"); }
    }
    void Remove(FrameworkElement r) { if (!S.Todos.Remove((Todo)r.Tag)) return; r.IsHitTestVisible = false; Fold(r, r.ActualHeight, 0, delegate { list.Children.Remove(r); }); Count(); }
    void Unfold(FrameworkElement r) { r.Measure(new Size(Math.Max(50, list.ActualWidth), 1000)); double h = r.DesiredSize.Height; r.Height = 0; Fold(r, 0, h, delegate { r.Height = double.NaN; }); }
    static void Fold(FrameworkElement e, double from, double to, Action then) { double t = 0; Loop.Run(delegate(double dt) { t += dt / .18; double k = Goo.Smooth(t); e.Height = Math.Max(0, from + (to - from) * k); e.Opacity = to > from ? k : 1 - k; if (t < 1) return true; then(); return false; }); }
    FrameworkElement Item(Todo i)
    {
        var ring = new Surface { Width = 22, Height = 22 }; var on = new Spring(i.Done ? 1 : 0); var t = Dock.Text(i.Text, 13.5, false, "TextBrush"); t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(6, 4, 4, 4);
        Action draw = delegate
        {
            double k = on.X, full = Goo.Clamp(k), r = 8.6 + 1.6 * Math.Sin(Math.PI * full); var c = new Point(11, 11); t.Opacity = 1 - .55 * full;
            ring.Paint(delegate(DrawingContext dc)
            {
                dc.DrawEllipse(null, new Pen((Brush)Application.Current.Resources["SubBrush"], 1.5), c, r, r); if (full <= 0) return;
                dc.DrawEllipse((Brush)Application.Current.Resources["AccentBrush"], null, c, (r + .7) * Math.Max(0, k), (r + .7) * Math.Max(0, k)); var g = new StreamGeometry(); double p = Goo.Clamp(full * 1.6 - .5); if (p <= 0) return;
                using (var x = g.Open()) { x.BeginFigure(new Point(6.8, 11.4), false, false); double q = Math.Min(1, p / .4); x.LineTo(new Point(6.8 + 2.9 * q, 11.4 + 2.9 * q), true, true); if (p > .4) { q = (p - .4) / .6; x.LineTo(new Point(9.7 + 5.6 * q, 14.3 - 6.2 * q), true, true); } }
                var a = ((SolidColorBrush)Application.Current.Resources["AccentBrush"]).Color; dc.DrawGeometry(null, new Pen(a.R * .3 + a.G * .59 + a.B * .11 > 170 ? Brushes.Black : Brushes.White, 1.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
            });
        };
        Button b = null; Action name = delegate { AutomationProperties.SetName(b, i.Text + (i.Done ? ", done" : ", to do")); t.TextDecorations = i.Done ? TextDecorations.Strikethrough : null; };
        b = Btn(ring, "", delegate { i.Done = !i.Done; on.To = i.Done ? 1 : 0; name(); Count(); Loop.Run(delegate(double dt) { bool busy = false; for (int n = 0, all = Loop.Steps(dt); n < all; n++) busy = on.Step(dt / all, 420, 24); draw(); return busy; }); }); b.Width = b.Height = 32; b.Padding = new Thickness(0); b.Margin = new Thickness(0, 2, 0, 0); b.VerticalAlignment = VerticalAlignment.Top; name(); draw();
        var row = new DockPanel { Tag = i, MinHeight = 36, Background = Brushes.Transparent, ClipToBounds = true }; var del = IconBtn("\uE711", "Remove " + i.Text, delegate { Remove(row); }); del.Opacity = .0; del.VerticalAlignment = VerticalAlignment.Top; row.MouseEnter += delegate { del.Opacity = 1; }; row.MouseLeave += delegate { if (!del.IsKeyboardFocused) del.Opacity = 0; }; del.GotKeyboardFocus += delegate { del.Opacity = 1; }; del.LostKeyboardFocus += delegate { del.Opacity = 0; };
        DockPanel.SetDock(del, System.Windows.Controls.Dock.Right); row.Children.Add(b); row.Children.Add(del); row.Children.Add(t); return row;
    }
}

// The screen as a still picture; a lens follows the mouse and shows the single dots. A click takes the colour, Esc or the right button leaves.
public class Picker : Window
{
    static readonly Pen grid = Goo.Ice(new Pen(Dock.B("#24808080"), 1)); static Picker one; const double R = 68; const int Dots = 11;
    readonly BitmapSource shot; readonly Surface lens = new Surface(); readonly Spring size = new Spring(0) { To = 1 }; readonly Action<Color> took; Point at; double dpi; bool taken, gone; Color c; readonly byte[] px = new byte[4];
    public static async void Open(System.Drawing.Rectangle scr, double dpi, Action<Color> done) // scr: the screen, in dots
    {
        if (one != null) { one.Leave(); return; }
        BitmapSource s; try { s = await System.Threading.Tasks.Task.Run(() => Glass.Picture(scr.Left, scr.Top, scr.Width, scr.Height)); } catch (Exception e) { App.Log(e); return; }
        if (one != null) return; one = new Picker(s, scr, dpi, done); one.Show(); Native.TakeFocus(new WindowInteropHelper(one).Handle); one.Activate();
    }
    Picker(BitmapSource s, System.Drawing.Rectangle scr, double scale, Action<Color> done)
    {
        shot = s; dpi = scale; took = done; Title = "Electron colour picker"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Cursor = Cursors.None; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = scr.Left / dpi; Top = scr.Top / dpi; Width = scr.Width / dpi; Height = scr.Height / dpi; Background = Goo.Ice(new ImageBrush(s) { Stretch = Stretch.Fill }); RenderOptions.SetBitmapScalingMode(lens, BitmapScalingMode.NearestNeighbor); Content = lens; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        SourceInitialized += delegate { Native.SetWindowPos(new WindowInteropHelper(this).Handle, (IntPtr)(-1), scr.Left, scr.Top, scr.Width, scr.Height, 0x10); Native.POINT p; if (Native.GetCursorPos(out p)) Look(new Point((p.X - scr.Left) / dpi, (p.Y - scr.Top) / dpi)); Loop.Run(Grow); };
        MouseMove += delegate(object o, MouseEventArgs e) { if (!taken) { Look(e.GetPosition(this)); Draw(); } };
        MouseLeftButtonUp += delegate { if (!taken) Take(); }; MouseRightButtonUp += delegate { Leave(); }; KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Leave(); else if (e.Key == Key.Enter && !taken) Take(); };
        Deactivated += delegate { Leave(); }; Closed += delegate { gone = true; one = null; };
        var tired = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) }; tired.Tick += delegate { Leave(); }; tired.Start(); Closed += delegate { tired.Stop(); }; // never left behind on the screen
    }
    void Look(Point p) { at = p; int x = Math.Max(0, Math.Min(shot.PixelWidth - 1, (int)(p.X * dpi))), y = Math.Max(0, Math.Min(shot.PixelHeight - 1, (int)(p.Y * dpi))); shot.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0); c = Color.FromRgb(px[2], px[1], px[0]); }
    void Take() { taken = true; size.Push(5); took(c); Loop.Run(Grow); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) }; t.Tick += delegate { t.Stop(); Leave(); }; t.Start(); }
    void Leave() { if (gone || size.To == 0) return; taken = true; size.To = 0; Loop.Run(Grow); }
    bool Grow(double dt)
    {
        if (gone) return false; bool busy = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = size.Step(dt / n, size.To == 0 ? 700 : 420, size.To == 0 ? 50 : 24);
        Draw(); if (size.To == 0 && size.X < .03) { gone = true; Close(); return false; } return busy;
    }
    public static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }
    void Draw()
    {
        lens.Paint(delegate(DrawingContext dc)
        {
            double k = Math.Max(0, size.X), r = R * k; if (r < 2) return; bool light = c.R * .3 + c.G * .59 + c.B * .11 > 150; int x = (int)(at.X * dpi), y = (int)(at.Y * dpi); double cell = 2 * R / Dots;
            for (int i = 4; i > 0; i--) dc.DrawEllipse(null, new Pen(Dock.B("#16000000"), i * 4), new Point(at.X, at.Y + 2), r + 5, r + 5);
            dc.PushTransform(new ScaleTransform(k, k, at.X, at.Y)); dc.PushClip(new EllipseGeometry(at, R, R)); dc.DrawRectangle(Brushes.Black, null, new Rect(at.X - R, at.Y - R, 2 * R, 2 * R));
            dc.DrawRectangle(new ImageBrush(shot) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((x - Dots / 2) * 96 / shot.DpiX, (y - Dots / 2) * 96 / shot.DpiY, Dots * 96 / shot.DpiX, Dots * 96 / shot.DpiY), Stretch = Stretch.Fill }, null, new Rect(at.X - R, at.Y - R, 2 * R, 2 * R));
            for (int i = 1; i < Dots; i++) { dc.DrawLine(grid, new Point(at.X - R + i * cell, at.Y - R), new Point(at.X - R + i * cell, at.Y + R)); dc.DrawLine(grid, new Point(at.X - R, at.Y - R + i * cell), new Point(at.X + R, at.Y - R + i * cell)); } dc.Pop();
            var box = new Rect(at.X - cell / 2, at.Y - cell / 2, cell, cell); dc.DrawRoundedRectangle(null, new Pen(light ? Brushes.Black : Brushes.White, 1.6), box, 2, 2);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(c), 7), at, R + 3, R + 3); dc.DrawEllipse(null, new Pen(Brushes.White, 1.5), at, R + 7, R + 7);
            var t = new FormattedText(taken && size.To == 1 ? "Copied " + Hex(c) : Hex(c), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 15, light ? Brushes.Black : Brushes.White, dpi);
            double w = t.Width + 28, down = at.Y + R + 60 > ActualHeight ? -R - 48 : R + 18; var pill = new Rect(Math.Max(6, Math.Min(ActualWidth - w - 6, at.X - w / 2)), at.Y + down, w, 32); dc.DrawRoundedRectangle(new SolidColorBrush(c), new Pen(Brushes.White, 1.5), pill, 16, 16); dc.DrawText(t, new Point(pill.X + 14, pill.Y + (32 - t.Height) / 2)); dc.Pop();
        });
    }
}
