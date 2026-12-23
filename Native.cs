using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public class Win { public IntPtr H; public string Title, Exe, Aumid; }

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint msg; public uint edge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt; ushort a, b, c; public IntPtr p; IntPtr p2; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPKEY { public Guid g; public uint id; }
    [StructLayout(LayoutKind.Sequential)] public struct MEMSTATUS { public int len; public int load; public ulong a, b, c, d, e, f, g; }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("gdi32")] static extern int D3DKMTSetProcessSchedulingPriorityClass(IntPtr p, int what);
    [DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr p, int what, ref POWER i, int size);
    [StructLayout(LayoutKind.Sequential)] struct POWER { public int version, mask, state; }
    public static void Ahead() // a game in the background may keep the graphics card and the processor full: the little we draw goes first, or everything stutters
    {
        try
        {
            using (var me = System.Diagnostics.Process.GetCurrentProcess())
            {
                D3DKMTSetProcessSchedulingPriorityClass(me.Handle, 4); me.PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
                var p = new POWER { version = 1, mask = 5 }; SetProcessInformation(me.Handle, 4, ref p, 12); // and Windows is not to save power on us or make our timers coarse
            }
        }
        catch (Exception e) { App.Log(e); }
    }
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    // Programs that run as administrator refuse all this from others, unless it comes the way the window's own menu says it; the taskbar of Windows does that too.
    static bool Menu(IntPtr h, int what) { return PostMessage(h, 0x112, (IntPtr)what, IntPtr.Zero); }
    public static void Shut(IntPtr h) { if (!PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero)) Menu(h, 0xF060); }
    public static void Minimise(IntPtr h) { if (!ShowWindowAsync(h, 6)) Menu(h, 0xF020); }
    public static void Restore(IntPtr h) { if (!ShowWindowAsync(h, 9)) Menu(h, 0xF120); }
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
    public static readonly UIntPtr Ours = (UIntPtr)0x4455534B; // marks keys we send, so our own hook ignores them
    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(ref Guid id, uint f, IntPtr t, out IntPtr p);

    public delegate void WinEvent(IntPtr hook, uint e, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent p, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("user32")] public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint f);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("shell32")] public static extern void SHChangeNotify(int what, int how, IntPtr a, IntPtr b);
    [DllImport("dwmapi")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref RECT margins);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();

    // Transparent, but still drawn by the graphics card. through: the mouse goes through it as well.
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    public static void SeeThrough(IntPtr h, bool through)
    {
        HwndSource.FromHwnd(h).AddHook(Stay); if (through) HwndSource.FromHwnd(h).AddHook(KeepLayered);
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08080080 | (through ? 0x20 : 0)); // LAYERED | NOACTIVATE | TOOLWINDOW
        SetLayeredWindowAttributes(h, 0, 255, 2);
        var all = new RECT { L = -1, T = -1, R = -1, B = -1 }; int on = 1;
        DwmExtendFrameIntoClientArea(h, ref all);
        DwmSetWindowAttribute(h, 3, ref on, 4); // no fade-in of its own
    }
    public static void WholeFrame(IntPtr h) { var all = new RECT { L = -1, T = -1, R = -1, B = -1 }; DwmExtendFrameIntoClientArea(h, ref all); } // the title bar's material behind the whole window
    // "Show desktop" and Win+D minimise whatever they can see, the bar too, and may never bring it back. None of these windows has a button to do that with, so each comes straight back.
    static IntPtr Stay(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == 5 && w == (IntPtr)1) Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send, (Action)delegate { ShowWindowAsync(h, 4); });
        return IntPtr.Zero;
    }
    // WPF takes LAYERED off again, and without it TRANSPARENT does nothing: the window then swallows every click on the screen.
    static IntPtr KeepLayered(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == 0x7C && w.ToInt32() == -20) { Marshal.WriteInt32(l, 4, Marshal.ReadInt32(l, 4) | 0x80020); handled = true; } // WM_STYLECHANGING
        return IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)] struct ACCENT { public int state, flags; public uint colour; public int anim; }
    [StructLayout(LayoutKind.Sequential)] struct WCA { public int attr; public IntPtr data; public int size; }
    [DllImport("user32")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WCA d);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr h, IntPtr r, bool draw);
    [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    // Live blur of whatever is behind the window, done by Windows itself; round corners and a shadow come with it.
    public static void Blur(IntPtr h, System.Windows.Media.Color c)
    {
        int round = 2, on = 1;
        DwmSetWindowAttribute(h, 33, ref round, 4); DwmSetWindowAttribute(h, 3, ref on, 4); DwmSetWindowAttribute(h, 20, ref on, 4);
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80); // TOOLWINDOW
        var a = new ACCENT { state = 4, flags = 2, colour = (uint)(c.A << 24 | c.B << 16 | c.G << 8 | c.R) };
        var p = Marshal.AllocHGlobal(Marshal.SizeOf(a));
        Marshal.StructureToPtr(a, p, false);
        var d = new WCA { attr = 19, data = p, size = Marshal.SizeOf(a) };
        SetWindowCompositionAttribute(h, ref d);
        Marshal.FreeHGlobal(p);
    }
    // Only this part of the window exists, for drawing and for the mouse; clicks anywhere else reach the app behind. Empty: all of it.
    [DllImport("gdi32")] static extern int CombineRgn(IntPtr to, IntPtr a, IntPtr b, int how);
    public static void Only(IntPtr h, System.Windows.Int32Rect a, System.Windows.Int32Rect b)
    {
        IntPtr p = CreateRectRgn(a.X, a.Y, a.X + a.Width, a.Y + a.Height), q = CreateRectRgn(b.X, b.Y, b.X + b.Width, b.Y + b.Height);
        CombineRgn(p, p, q, 2); DeleteObject(q); SetWindowRgn(h, p, true); // p now belongs to the window
    }
    public static void Only(IntPtr h, int left, int top, int right, int bottom) { SetWindowRgn(h, right <= left ? IntPtr.Zero : CreateRectRgn(left, top, right, bottom), true); }

    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr p, uint code);
    public const uint Broken = 0xE0454C45; // exit code that asks the helper process for a fresh start
    public static void Die() { TerminateProcess(GetCurrentProcess(), Broken); }

    public static void ThemeChanged() { IntPtr r; SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 200, out r); }

    // Only the app that got the last input may take focus, so press an unassigned key first. Never AttachThreadInput: it shares
    // the other app's mouse too, so a busy game would freeze ours and a hidden pointer would stay hidden over our menu.
    public static void TakeFocus(IntPtr h) { Keys(0xE8); SetForegroundWindow(h); }
    // Start menu ids of plain programs are paths, sometimes with a known folder id in front.
    public static string AppPath(string id)
    {
        if (id.Length > 2 && id[1] == ':') return id;
        Guid g; IntPtr p;
        int e = id.IndexOf('}');
        if (id[0] != '{' || !Guid.TryParse(id.Substring(0, e + 1), out g) || SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out p) != 0) return null;
        string s = Marshal.PtrToStringUni(p) + id.Substring(e + 1);
        Marshal.FreeCoTaskMem(p);
        return s;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint p, StringBuilder s, uint f);
    [DllImport("user32")] public static extern uint GetSysColor(int i);
    [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT v, int s);
    public static bool Frame(IntPtr h, out RECT r) { return DwmGetWindowAttribute(h, 9, out r, 16) == 0 || GetWindowRect(h, out r); } // the window as it is seen, without the invisible border around it
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    public static string ExeOf(int pid) // empty if it has closed or may not be read; far quicker than Process, which lists every program first
    {
        IntPtr p = OpenProcess(0x1000, false, (uint)pid); if (p == IntPtr.Zero) return "";
        var s = new StringBuilder(1024); int n = 1024; bool ok = QueryFullProcessImageName(p, 0, s, ref n); CloseHandle(p);
        return ok ? s.ToString() : "";
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MEMSTATUS m);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [DllImport("ole32")] static extern int PropVariantClear(ref PROPVARIANT p);
    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr bc, int f, ref Guid iid, out IPropertyStore s);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid iid, out IShellItemImageFactory f);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE s, int f, out IntPtr hbm); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint c);
        [PreserveSig] int GetAt(uint i, out PROPKEY k);
        [PreserveSig] int GetValue(ref PROPKEY k, out PROPVARIANT v);
    }

    static string Prop(IPropertyStore s, string guid, uint id)
    {
        var k = new PROPKEY { g = new Guid(guid), id = id };
        PROPVARIANT v;
        try
        {
            if (s.GetValue(ref k, out v) != 0) return "";
            string r = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            return r ?? "";
        }
        finally { Marshal.ReleaseComObject(s); }
    }
    const string AumidKey = "9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3";
    static Guid StoreIid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    public static string FileAumid(string path)
    {
        IPropertyStore s;
        return SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref StoreIid, out s) == 0 ? Prop(s, AumidKey, 5) : "";
    }
    public static string FileTarget(string lnk) // System.Link.TargetParsingPath
    {
        IPropertyStore s;
        return SHGetPropertyStoreFromParsingName(lnk, IntPtr.Zero, 0, ref StoreIid, out s) == 0 ? Prop(s, "B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2) : "";
    }

    public static bool Mine(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return pid == (uint)Me; }
    static readonly int Me = Process.GetCurrentProcess().Id;
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }

    // Identity of a window never changes, so cache it: the dock polls twice a second.
    static readonly Dictionary<IntPtr, Win> known = new Dictionary<IntPtr, Win>();

    public static List<Win> Windows()
    {
        var list = new List<Win>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true;
            int ex = GetWindowLong(h, -20);
            bool app = (ex & 0x40000) != 0;
            if (!app && ((ex & 0x80) != 0 || (ex & 0x08000000) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return true;
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            var t = new StringBuilder(300);
            GetWindowText(h, t, 300);
            if (t.Length == 0) return true;
            string c = Class(h);
            if (c == "Progman" || c == "Windows.UI.Core.CoreWindow") return true;
            Win w;
            if (!known.TryGetValue(h, out w)) known[h] = w = Identify(h);
            w.Title = t.ToString();
            if (w.Exe != "" || w.Aumid != "") list.Add(w);
            return true;
        }, IntPtr.Zero);
        var live = new HashSet<IntPtr>();
        foreach (var w in list) live.Add(w.H);
        foreach (var h in new List<IntPtr>(known.Keys)) if (!live.Contains(h)) known.Remove(h);
        return list;
    }

    public static Win Identify(IntPtr h)
    {
        var w = new Win { H = h, Exe = "", Aumid = "" };
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        IntPtr p = OpenProcess(0x1000, false, pid);
        if (p != IntPtr.Zero)
        {
            var s = new StringBuilder(1024); int n = 1024;
            if (QueryFullProcessImageName(p, 0, s, ref n)) w.Exe = s.ToString();
            n = 1024; s.Length = 0;
            if (GetApplicationUserModelId(p, ref n, s) == 0) w.Aumid = s.ToString();
            CloseHandle(p);
        }
        IPropertyStore ps;
        if (SHGetPropertyStoreForWindow(h, ref StoreIid, out ps) == 0)
        {
            string a = Prop(ps, AumidKey, 5);
            if (a != "") w.Aumid = a;
        }
        return w;
    }

    public static BitmapSource Icon(string parsingName, int size)
    {
        IShellItemImageFactory f;
        var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
        if (string.IsNullOrEmpty(parsingName) || SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out f) != 0) return null;
        IntPtr bmp;
        int hr = f.GetImage(new SIZE { cx = size, cy = size }, 4, out bmp); // SIIGBF_ICONONLY
        Marshal.ReleaseComObject(f);
        if (hr != 0) return null;
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally { DeleteObject(bmp); }
    }

    public static void Keys(params byte[] ks)
    {
        foreach (var k in ks) keybd_event(k, 0, 0, Ours);
        for (int i = ks.Length - 1; i >= 0; i--) keybd_event(ks[i], 0, 2, Ours);
    }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m, [MarshalAs(UnmanagedType.LPWStr)] string w);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint i);
        uint GetMonitorDevicePathCount();
        RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string m);
    }
    public static string Wallpaper(System.Drawing.Rectangle on) // each screen can have its own
    {
        try
        {
            var d = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")));
            for (uint i = 0, n = d.GetMonitorDevicePathCount(); i < n; i++)
            {
                string m = d.GetMonitorDevicePathAt(i), f; RECT r;
                try { r = d.GetMonitorRECT(m); } catch (COMException) { continue; } // not connected now
                if (r.L == on.X && r.T == on.Y && File.Exists(f = d.GetWallpaper(m))) return f;
            }
        }
        catch (Exception) { } // the picture of the main screen will do
        return Wallpaper();
    }
    public static string Wallpaper()
    {
        var s = new StringBuilder(520);
        SystemParametersInfo(0x73, 520, s, 0);
        if (s.Length == 0) return null; // solid colour desktop; the cached picture below would be stale
        if (File.Exists(s.ToString())) return s.ToString();
        string t = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(t) ? t : null;
    }
}

// Hides the Windows taskbar and guarantees it can come back: the original auto-hide state is
// kept in a file, so a crash, a kill or a power cut can still be undone on the next run.
public static class Taskbar
{
    public static string Marker = Path.Combine(Settings.Dir, "taskbar.orig");
    public static volatile bool Away; // the Windows taskbar should be out of sight; the tray thread sees to it

    // Our tray (Tray.cs) owns a window with the same class name, so skip that one.
    public static IntPtr Real()
    {
        IntPtr h = IntPtr.Zero;
        while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero && h == Tray.Own) { }
        return h;
    }
    static Native.APPBARDATA Data()
    {
        var d = new Native.APPBARDATA();
        d.cbSize = Marshal.SizeOf(d);
        d.hWnd = Real();
        return d;
    }
    static void SetState(int s) { var d = Data(); d.lParam = (IntPtr)s; Native.SHAppBarMessage(10, ref d); }

    static IEnumerable<IntPtr> Bars() // one on every screen
    {
        IntPtr h = Real(); if (h != IntPtr.Zero) yield return h;
        IntPtr s = IntPtr.Zero;
        while ((s = Native.FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) yield return s;
    }
    public static void Show(bool on) // never waits for Explorer: when that hangs, we must not
    {
        foreach (var h in Bars()) if (Native.IsWindowVisible(h) != on) Native.ShowWindowAsync(h, on ? 8 : 0);
    }
    // Windows shows its bar again whenever it likes, and hiding it afterwards always comes a moment late, longer still beside a game. So it is made see-through as well: nobody sees that moment.
    // The first time this does wait for Explorer, so only the tray thread and the way out use it.
    public static void Clear(bool on)
    {
        foreach (var h in Bars())
        {
            uint key, f; byte a; bool clear = Native.GetLayeredWindowAttributes(h, out key, out a, out f) && a == 0 && (f & 2) != 0; int ex = Native.GetWindowLong(h, -20);
            if (clear == on) continue;
            if (on) { Native.SetWindowLong(h, -20, ex | 0x80000); Native.SetLayeredWindowAttributes(h, 0, 0, 2); }
            else { Native.SetLayeredWindowAttributes(h, 0, 255, 2); Native.SetWindowLong(h, -20, ex & ~0x80000); }
        }
    }
    public static void Hide()
    {
        Away = true;
        if (Real() == IntPtr.Zero) return; // Explorer is not up yet; it tells us when it is
        using (App.Turn())
        {
            if (!File.Exists(Marker)) { var d = Data(); File.WriteAllText(Marker, Native.SHAppBarMessage(4, ref d).ToInt64().ToString()); }
            SetState(1); // auto-hide frees the space the hidden bar would still reserve
        }
        Show(false);
    }
    public static void Peek() { Away = false; SetState(0); Clear(false); Show(true); } // keeps the marker, so Hide() or Restore() can follow
    public static void Restore()
    {
        Away = false; Clear(false);
        if (!File.Exists(Marker) || Real() == IntPtr.Zero) return; // without Explorer there is nothing to restore: keep the note for later
        int s;
        int.TryParse(File.ReadAllText(Marker), out s);
        SetState(s);
        Show(true);
        File.Delete(Marker);
    }
}
