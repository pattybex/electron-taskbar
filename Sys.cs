using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

// Opens our menus from the Windows key. Runs on its own thread: Windows drops a keyboard hook
// that answers slowly, and the UI thread can be busy.
public static class WinKey
{
    [StructLayout(LayoutKind.Sequential)] struct KBD { public int vk, scan, flags, time; public UIntPtr extra; }
    delegate IntPtr Proc(int n, IntPtr w, ref KBD k);
    [DllImport("user32")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint tid);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, ref KBD k);
    [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string s);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32")] static extern void mouse_event(int f, int x, int y, int d, UIntPtr extra);

    public static volatile bool Enabled;
    static Action<string> on;
    static Proc keep; // the hook holds no reference of its own
    static bool held, combo;
    static int swallowed, seen = Environment.TickCount - 9999; // when the hook last saw the Windows key go down

    public static void Start(Action<string> action)
    {
        on = action; keep = Hook;
        var t = new Thread(delegate()
        {
            SetThreadPriority(GetCurrentThread(), 15); // a game that keeps every core busy must not make us answer late; there is next to nothing to do here
            IntPtr hook = SetWindowsHookEx(13, keep, GetModuleHandle(null), 0);
            // Windows drops the hook without a word if it ever answers late, and the key would open the old menu from then on. So put it back regularly.
            var again = new System.Windows.Forms.Timer { Interval = 15000 };
            again.Tick += delegate { UnhookWindowsHookEx(hook); hook = SetWindowsHookEx(13, keep, GetModuleHandle(null), 0); };
            again.Start(); Watch();
            System.Windows.Forms.Application.Run();
        }) { IsBackground = true };
        t.Start();
    }
    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    static void Fire(string what)
    {
        Native.Keys(0xE8); // an unassigned key: Windows then sees a combination and keeps its own menu shut
        on(what);
    }
    static IntPtr Hook(int n, IntPtr w, ref KBD k)
    {
        if (n >= 0 && Enabled && k.extra != Native.Ours && Handle(k.vk, w.ToInt32() == 0x100 || w.ToInt32() == 0x104)) return (IntPtr)1;
        return CallNextHookEx(IntPtr.Zero, n, w, ref k);
    }
    // While a program with administrator rights is in front (Marvel Rivals, Task Manager), Windows keeps the keyboard from us, and the key opens its own menu.
    // The search box of that menu, a program of its own, gets the focus some 80 ms before anything can be seen; on a slow PC, or one without Windows Search, the menu is there at once.
    // Windows then refuses the focus to everyone, except to a window that is clicked: so we click one of ours, a dot under the mouse, or in a corner when the menu
    // lies over the mouse already. Its menu then closes, or never appears, and ours takes over from the dot.
    // But that is only the net. A hotkey does reach us, so we hear the press; the release would then open their menu, unless the focus is ours by then:
    // with the dot in front we get to see the keys again, and all goes as it does anywhere else. Any other key gives the focus back to the game first.
    sealed class Dot : System.Windows.Forms.Form { protected override void WndProc(ref System.Windows.Forms.Message m) { if (m.Msg == 0x312) Pressed(); base.WndProc(ref m); } }
    static Native.WinEvent front; static Dot dot; static int took; static IntPtr game, mark; // game: who had the focus before the dot, whose window is mark
    public static IntPtr Past(IntPtr h) { return h == mark ? game : h; }
    static readonly System.Windows.Forms.Timer sure = new System.Windows.Forms.Timer { Interval = 90 };
    static void Watch()
    {
        dot = new Dot { FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, ShowInTaskbar = false, Opacity = .01 };
        dot.MouseDown += delegate { sure.Stop(); on("instead"); }; dot.Deactivate += delegate { dot.Hide(); };
        sure.Tick += delegate { sure.Stop(); dot.Hide(); if (Theirs(Native.GetForegroundWindow())) Shut(); }; // something ate the click
        mark = dot.Handle; RegisterHotKey(dot.Handle, 1, 0x4008, 0x5B); RegisterHotKey(dot.Handle, 2, 0x4008, 0x5C); front = Missed; Native.SetWinEventHook(3, 3, IntPtr.Zero, front, 0, 0, 2); Native.SetWinEventHook(0x8018, 0x8018, IntPtr.Zero, front, 0, 0, 2); // a window got the focus; one became visible, for when the game keeps the focus
    }
    static void Pressed()
    {
        if (!Enabled) return; if (Environment.TickCount - seen < 200) { Native.Keys(0xE8); return; } // nothing kept the key from us; but a game can have the focus again by the time it is let go of. Not "held": a release we never got to see, in a game, would leave that on for good
        game = Native.GetForegroundWindow(); Native.SetWindowPos(dot.Handle, (IntPtr)(-1), -30000, -30000, 5, 5, 0x10); dot.Show(); Native.SetForegroundWindow(dot.Handle);
        combo = false; held = Down(0x5B) || Down(0x5C); if (held) Native.Keys(0xE8); else Back(); // from here on it is a combination to Windows, whoever gets to see the release. Let go of already: Missed is next
    }
    static void Back() { if (Native.GetForegroundWindow() == dot.Handle) Native.SetForegroundWindow(game); dot.Hide(); }
    static bool Theirs(IntPtr h)
    {
        if (Native.Class(h) != "Windows.UI.Core.CoreWindow") return false;
        uint pid; Native.GetWindowThreadProcessId(h, out pid); return Regex.IsMatch(Native.ExeOf((int)pid), @"\\(SearchHost|SearchApp|StartMenuExperienceHost)\.exe$", RegexOptions.IgnoreCase);
    }
    static void Missed(IntPtr k, uint ev, IntPtr h, int obj, int child, uint th, uint tm)
    {
        if (obj != 0) return; bool theirs = Theirs(h); if (ev == 3 && !theirs) game = h; if (!Enabled || ev != 3 && Environment.TickCount - took < 1000 || !theirs) return; // both at once are one opening
        took = Environment.TickCount; sure.Stop(); Native.POINT p; Native.GetCursorPos(out p); var b = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).Bounds;
        foreach (var at in Spots(p, b))
        {
            dot.Show(); Native.SetWindowPos(dot.Handle, (IntPtr)(-1), at.X - 2, at.Y - 2, 5, 5, 0x10);
            if (WindowFromPoint(at) != dot.Handle) continue; // something lies over it: that must not get the click
            bool away = at.X != p.X || at.Y != p.Y; if (away) { ClipCursor(IntPtr.Zero); SetCursorPos(at.X, at.Y); }
            mouse_event(2, 0, 0, 0, Native.Ours); mouse_event(4, 0, 0, 0, Native.Ours); if (away) SetCursorPos(p.X, p.Y);
            sure.Start(); return;
        }
        dot.Hide(); Shut();
    }
    public static Native.POINT[] Spots(Native.POINT mouse, System.Drawing.Rectangle b) // where the click may go, best first: the menu of Windows never reaches all of them
    {
        Func<int, int, Native.POINT> at = (x, y) => new Native.POINT { X = x, Y = y }; int l = b.Left + 6, t = b.Top + 6, r = b.Right - 7, d = b.Bottom - 7;
        return new[] { mouse, at(l, t), at(r, t), at(l, (t + d) / 2), at(r, (t + d) / 2), at(r, d), at(l, d) };
    }
    static void Shut() { Native.Keys(0x1B); on("instead"); } // its menu does listen to our keys: Esc closes it
    [DllImport("user32")] static extern bool ClipCursor(IntPtr r);
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("kernel32")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32")] static extern bool SetThreadPriority(IntPtr t, int p);
    static bool Handle(int vk, bool down)
    {
        if (vk == 0x5B || vk == 0x5C)
        {
            if (down) { combo = false; held = true; seen = Environment.TickCount; } // always a new press: once another key is down, this one no longer repeats
            else { if (held && !combo) Fire("start"); held = false; }
            return false;
        }
        if (!down) { if (vk == swallowed) swallowed = 0; return false; }
        if (vk == swallowed) return true; // key repeat
        bool mods = Down(0x10) || Down(0x11) || Down(0x12);
        if (vk == 0x1B && Down(0x11) && !Down(0x10) && !Down(0x12)) { swallowed = vk; on("start"); return true; } // Ctrl+Esc
        if (!held) return false;
        if (!Down(0x5B) && !Down(0x5C)) { held = false; return false; } // release was missed, e.g. after Win+L
        combo = true;
        string what = mods ? null : vk == 'S' || vk == 'Q' ? "search" : vk == 'N' ? "calendar" : vk == 'A' ? "quick" : null;
        if (what == null) { if (dot.Visible) Back(); return false; }
        swallowed = vk;
        Fire(what);
        return true;
    }
}

public class AppEntry { public string Id, Name, Shell, Art; public bool Game; }

// Every installed app, from the same list the Windows Start menu uses, plus Steam games without a shortcut.
public static class Apps
{
    public static volatile List<AppEntry> All = new List<AppEntry>();
    public static event Action Loaded;
    public static volatile AppEntry LastGame; // the Steam game played most recently
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    static readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
    static readonly Regex game = new Regex(@"^steam://run|roblox\.player|solitaire|minecraft|^com\.epicgames|\\steamapps\\common\\|riot games|fortnite", RegexOptions.IgnoreCase);
    static readonly Regex junk = new Regex(@"^https?:|\.(html?|txt|pdf|chm|url)$", RegexOptions.IgnoreCase);

    static Apps()
    {
        var t = new Thread(delegate() { foreach (var a in work.GetConsumingEnumerable()) try { a(); } catch (Exception e) { App.Log(e); } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); // the shell's icon and folder objects need it
        t.Start();
    }

    static DateTime looked;
    public static void RefreshIfOld() { if (looked < DateTime.Now.AddMinutes(-3)) Refresh(); }
    public static void Refresh()
    {
        looked = DateTime.Now;
        work.Add(delegate
        {
            var l = new List<AppEntry>();
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
            {
                string name = i.Name, path = i.Path;
                if (junk.IsMatch(path) || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(new AppEntry { Name = name, Shell = @"shell:AppsFolder\" + path, Id = path.StartsWith("steam:") ? path : @"shell:AppsFolder\" + path, Game = game.IsMatch(path) });
            }
            Steam(l);
            l = l.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (l.Select(a => a.Id).SequenceEqual(All.Select(a => a.Id))) return; // nothing new: an open menu need not draw itself again
            All = l;
            if (Loaded != null) Loaded();
        });
    }
    static void Steam(List<AppEntry> l)
    {
        string root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        string vdf = root == null ? null : Path.Combine(root, @"steamapps\libraryfolders.vdf");
        if (vdf == null || !File.Exists(vdf)) return;
        long latest = 0;
        foreach (Match lib in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
        {
            string dir = Path.Combine(lib.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.GetFiles(dir, "appmanifest_*.acf"))
            {
                string id = Regex.Match(f, @"(\d+)\.acf$").Groups[1].Value, url = "steam://rungameid/" + id;
                if (id == "228980") continue; // Steam's shared runtime
                string text = File.ReadAllText(f); long played; long.TryParse(Regex.Match(text, "\"LastPlayed\"\\s+\"(\\d+)\"").Groups[1].Value, out played);
                var known = l.FirstOrDefault(a => a.Id == url);
                if (known != null) { if (played > latest) { latest = played; LastGame = known; } continue; }
                string cache = Path.Combine(root, @"appcache\librarycache\" + id);
                l.Add(new AppEntry { Id = url, Game = true, Name = Regex.Match(text, "\"name\"\\s+\"(.+?)\"").Groups[1].Value,
                    Art = new[] { "library_600x900.jpg", "header.jpg" }.Select(n => Path.Combine(cache, n)).FirstOrDefault(File.Exists) });
                if (played > latest) { latest = played; LastGame = l[l.Count - 1]; }
            }
        }
    }

    public static AppEntry Find(string id, string name)
    {
        // By name as a fallback: some apps (Roblox Studio) live in a folder that changes with every update.
        var e = All.FirstOrDefault(a => a.Id == id) ?? All.FirstOrDefault(a => a.Name == name);
        if (e == null && id.Length > 2 && id[1] == ':' && File.Exists(id)) e = new AppEntry { Id = id, Shell = id, Name = name };
        return e;
    }

    public static ImageSource LoadIcon(AppEntry e)
    {
        ImageSource i = e.Shell != null ? Native.Icon(e.Shell, 80) : null;
        if (i == null && e.Art != null)
        {
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 128; b.UriSource = new Uri(e.Art); b.EndInit();
            int s = Math.Min(b.PixelWidth, b.PixelHeight);
            i = new CroppedBitmap(b, new Int32Rect((b.PixelWidth - s) / 2, 0, s, s)); i.Freeze();
        }
        return i;
    }
    public static void IconInto(AppEntry e, Image img)
    {
        lock (icons) { ImageSource s; if (icons.TryGetValue(e.Id, out s)) { img.Source = s; return; } }
        work.Add(delegate
        {
            ImageSource s;
            lock (icons) icons.TryGetValue(e.Id, out s);
            if (s == null) { s = LoadIcon(e); lock (icons) icons[e.Id] = s; }
            img.Dispatcher.BeginInvoke((Action)delegate { img.Source = s; });
        });
    }

    public static void Launch(string id, string name) // on its own thread: starting a program can take a while, and the animation is running
    {
        var t = new Thread(delegate() { Start(id, name); }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }
    static void Start(string id, string name)
    {
        try
        {
            if (id.StartsWith("shell:")) Process.Start("explorer.exe", "\"" + id + "\"");
            else Process.Start(new ProcessStartInfo(id) { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
        }
        catch (Exception ex) { MessageBox.Show("Could not open " + name + ".\n" + ex.Message, "Electron"); }
    }

    // Best match first: whole start, then start of any word, then anywhere.
    public static int Score(string name, string q)
    {
        int i = name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase);
        return i < 0 ? 0 : i == 0 ? 3 : !char.IsLetterOrDigit(name[i - 1]) ? 2 : 1;
    }

    public static string Clean(string q) { return Regex.Replace(q, @"['""%_\[\]]", " ").Trim(); }
    public static List<string> Files(string q) // Windows' own file index
    {
        var l = new List<string>();
        q = Clean(q);
        if (q.Length < 2) return l;
        using (var c = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'"))
        {
            c.Open();
            string sql = "SELECT TOP 6 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND System.FileName LIKE '%" + q + "%' AND NOT System.ItemPathDisplay LIKE '%\\AppData\\%' ORDER BY System.DateModified DESC";
            using (var cmd = new OleDbCommand(sql, c))
            using (var r = cmd.ExecuteReader()) while (r.Read()) if (!r.IsDBNull(0)) l.Add(r.GetString(0));
        }
        return l;
    }
}

public static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnum { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IDevices l); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int how, out IProps p); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDevice d); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IProps { int a(); int b(); [PreserveSig] int GetValue(ref KEY k, out VALUE v); }
    [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid Set; public int Id; } [StructLayout(LayoutKind.Sequential)] struct VALUE { public ushort Kind; ushort a, b, c; public IntPtr P; IntPtr d; }
    [DllImport("ole32")] static extern int PropVariantClear(ref VALUE v);
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class Policy { } // not documented, but the same since Windows 7; every program that switches the sound output uses it
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicy { int a(); int b(); int c(); int d(); int e(); int f(); int g(); int h(); int i(); int j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

    public class Output { public string Id, Name; public bool Now; }
    public static List<Output> Outputs() // speakers, headphones and screens the sound can come out of; from a background thread
    {
        var l = new List<Output>(); var e = (IEnum)new Enumerator(); IDevices all; IDevice d; int n; string id, now = null;
        if (e.GetDefaultAudioEndpoint(0, 1, out d) == 0) d.GetId(out now);
        if (e.EnumAudioEndpoints(0, 1, out all) != 0 || all.GetCount(out n) != 0) return l;
        for (int i = 0; i < n; i++)
        {
            IProps p; VALUE v; var k = new KEY { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; if (all.Item(i, out d) != 0 || d.GetId(out id) != 0 || d.OpenPropertyStore(0, out p) != 0 || p.GetValue(ref k, out v) != 0) continue;
            l.Add(new Output { Id = id, Now = id == now, Name = (v.Kind == 31 ? Marshal.PtrToStringUni(v.P) : null) ?? "Sound output" }); PropVariantClear(ref v);
        }
        return l;
    }
    public static string Default() { IDevice d; string id; return ((IEnum)new Enumerator()).GetDefaultAudioEndpoint(0, 1, out d) == 0 && d.GetId(out id) == 0 ? id : null; }
    public static bool Use(string id) { var p = (IPolicy)new Policy(); bool ok = true; for (int role = 0; role < 3; role++) ok &= p.SetDefaultEndpoint(id, role) == 0; return ok; }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        int a(); int b(); int c(); int d();
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid g);
        int e();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        int f(); int g(); int h(); int i();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    public static object Open(string iid) // a service of the default speakers
    {
        IDevice d; object o; var g = new Guid(iid);
        return ((IEnum)new Enumerator()).GetDefaultAudioEndpoint(0, 1, out d) == 0 && d.Activate(ref g, 23, IntPtr.Zero, out o) == 0 ? o : null;
    }
    static Guid none = Guid.Empty;
    static IVolume Get(bool mic)
    {
        IDevice d; object o;
        var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        if (((IEnum)new Enumerator()).GetDefaultAudioEndpoint(mic ? 1 : 0, mic ? 2 : 1, out d) != 0) return null; // no such device
        return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? (IVolume)o : null;
    }
    public static double Volume
    {
        get { float v = 0; var a = Get(false); if (a != null) a.GetMasterVolumeLevelScalar(out v); return Math.Round(v * 100); }
        set { var a = Get(false); if (a != null) a.SetMasterVolumeLevelScalar((float)(value / 100), ref none); }
    }
    public static bool? Muted(bool mic) { bool m; var a = Get(mic); if (a == null) return null; a.GetMute(out m); return m; }
    public static void Mute(bool mic, bool on) { var a = Get(mic); if (a != null) a.SetMute(on, ref none); }
}

// The volume of one app, as in the Windows volume mixer. Call from a background thread.
public static class AppVolume
{
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { int a(); int b(); [PreserveSig] int GetSessionEnumerator(out ISessions s); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession { [PreserveSig] int GetState(out int s); int b(); int c(); int d(); int e(); int f(); int g(); int h(); int i(); int j(); int k(); [PreserveSig] int GetProcessId(out int pid); }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimple { [PreserveSig] int SetMasterVolume(float v, ref Guid g); [PreserveSig] int GetMasterVolume(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }

    public static IEnumerable<Tuple<int, object>> Sessions() // every sound of the default output: the program it belongs to (0 for Windows itself), and the thing to set it with
    {
        var m = Audio.Open("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F") as IManager; ISessions all; int n;
        if (m == null || m.GetSessionEnumerator(out all) != 0 || all.GetCount(out n) != 0) yield break;
        for (int i = 0; i < n; i++)
        {
            object o; int pid, state; if (all.GetSession(i, out o) != 0) continue;
            var s = o as ISession; if (s == null || s.GetState(out state) != 0 || state == 2 || s.GetProcessId(out pid) < 0) continue; // 2: its program has closed
            yield return Tuple.Create(pid, o);
        }
    }


    static IEnumerable<ISimple> Of(string app) // app is the id the player gives Windows, such as "Spotify.exe" or "Chrome"
    {
        var m = string.IsNullOrEmpty(app) ? null : Audio.Open("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F") as IManager;
        ISessions all; int n;
        if (m == null || m.GetSessionEnumerator(out all) != 0 || all.GetCount(out n) != 0) yield break;
        for (int i = 0; i < n; i++)
        {
            object o; int pid;
            if (all.GetSession(i, out o) != 0) continue;
            var s = o as ISession;
            if (s == null || s.GetProcessId(out pid) < 0 || pid == 0 || !Matches(app, Path.GetFileNameWithoutExtension(Native.ExeOf(pid)))) continue;
            yield return (ISimple)o;
        }
    }
    public static bool Matches(string app, string process) { return process != "" && app.IndexOf(process, StringComparison.OrdinalIgnoreCase) >= 0; }
    public static double? Get(string app) { foreach (var s in Of(app)) { float v; if (s.GetMasterVolume(out v) == 0) return v * 100; } return null; }
    public static void Set(string app, double v) { var g = Guid.Empty; foreach (var s in Of(app)) s.SetMasterVolume((float)(v / 100), ref g); }
}

public class Track
{
    public string Title, Artist, App; public bool Playing, CanSeek; public BitmapImage Art; public double Length, Position; public DateTime At; // seconds; Position was true at At
    public double Here { get { return Math.Max(0, Math.Min(Length, Position + (Playing ? (DateTime.UtcNow - At).TotalSeconds : 0))); } }
    public static string Clock(double s) { return (int)s / 60 + ":" + ((int)s % 60).ToString("00"); }
}

// Blocking wrappers, call from a background thread.
public static class WinRt
{
    static T Wait<T>(Windows.Foundation.IAsyncOperation<T> o)
    {
        for (int i = 0; o.Status == Windows.Foundation.AsyncStatus.Started && i < 1000; i++) Thread.Sleep(5);
        return o.GetResults();
    }
    static Windows.Devices.Radios.Radio Find(bool bluetooth)
    {
        var kind = bluetooth ? Windows.Devices.Radios.RadioKind.Bluetooth : Windows.Devices.Radios.RadioKind.WiFi;
        return Wait(Windows.Devices.Radios.Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == kind);
    }
    public static bool? Radio(bool bluetooth) { var r = Find(bluetooth); return r == null ? (bool?)null : r.State == Windows.Devices.Radios.RadioState.On; }
    public static void SetRadio(bool bluetooth, bool on)
    {
        var r = Find(bluetooth);
        if (r != null) Wait(r.SetStateAsync(on ? Windows.Devices.Radios.RadioState.On : Windows.Devices.Radios.RadioState.Off));
    }

    public static void Seek(double seconds) { var s = players == null ? null : players.GetCurrentSession(); if (s != null) Wait(s.TryChangePlaybackPositionAsync((long)(seconds * 1e7))); }
    static Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager players; static string artKey; static BitmapImage art;
    public static Track Playing()
    {
        if (players == null) players = Wait(Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        var s = players.GetCurrentSession();
        if (s == null) return null;
        var p = Wait(s.TryGetMediaPropertiesAsync());
        string key = p.Title + "|" + p.Artist;
        if (key != artKey)
        {
            art = null;
            if (p.Thumbnail != null)
            {
                var st = Wait(p.Thumbnail.OpenReadAsync());
                var rd = new Windows.Storage.Streams.DataReader(st);
                var load = rd.LoadAsync((uint)st.Size);
                while (load.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(5);
                var b = new byte[load.GetResults()];
                rd.ReadBytes(b);
                var i = new BitmapImage();
                i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = 160; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze();
                art = i;
            }
            if (art != null) artKey = key; // players often send the cover a moment after the title
        }
        var line = s.GetTimelineProperties();
        return new Track { App = s.SourceAppUserModelId, Length = (line.EndTime - line.StartTime).TotalSeconds, Position = (line.Position - line.StartTime).TotalSeconds, At = line.LastUpdatedTime.UtcDateTime, CanSeek = s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled, Title = p.Title, Artist = p.Artist, Art = art, Playing = s.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing };
    }
}
