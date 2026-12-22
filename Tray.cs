using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public class TrayIcon
{
    public uint Hwnd, Id, Callback, Version, HIcon; public string Tip = ""; public Guid Guid; public bool Hidden; public ImageSource Image;
}

// Apps announce their tray icons to whichever window has the taskbar's class name and is in front.
// This one listens, remembers the icons and passes every message on, so Windows' own tray stays right too.
public static class Tray
{
    public static readonly List<TrayIcon> Icons = new List<TrayIcon>(); // lock it
    public static event Action Changed;
    public static IntPtr Own;

    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint style; public WndProc proc; public int a, b; public IntPtr inst, icon, cursor, brush; public string menu, name; }
    [StructLayout(LayoutKind.Sequential)] struct COPYDATA { public IntPtr kind; public int size; public IntPtr data; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string c, string t, uint style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(uint pid);
    static WndProc keep;

    public static void Start()
    {
        var t = new Thread(delegate()
        {
            keep = Proc;
            var c = new WNDCLASS { proc = keep, name = "Shell_TrayWnd", inst = Marshal.GetHINSTANCE(typeof(Tray).Module) };
            if (RegisterClass(ref c) == 0) return;
            var timer = new System.Windows.Forms.Timer { Interval = 500 };
            timer.Tick += delegate { Guard(c.inst); };
            timer.Start(); Guard(c.inst);
            System.Windows.Forms.Application.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }
    // Windows shows its taskbar again whenever a window opens or wants attention. Hide it the moment that happens.
    static uint shell; static IntPtr hook; static Native.WinEvent shown; // the delegate must stay referenced while hooked
    static void Watch()
    {
        uint pid; Native.GetWindowThreadProcessId(Taskbar.Real(), out pid);
        if (pid != shell) // another Explorer than before
        {
            if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
            shell = pid; shown = shown ?? delegate(IntPtr k, uint e, IntPtr h, int obj, int child, uint th, uint tm) { if (obj == 0 && Taskbar.Away) Taskbar.Show(false); };
            hook = Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, shown, pid, 0, 0);
        }
        if (Taskbar.Away) { Taskbar.Show(false); Taskbar.Clear(true); if (!Taskbar.Away) Taskbar.Clear(false); } // it may have been asked back meanwhile
    }
    static int calm = 240; // half seconds after our start in which a slow answer is normal: the PC may be starting up too
    static int silent; // half seconds since the bar last gave a sign of life
    static void Guard(IntPtr inst)
    {
        if (calm > 0) calm--;
        if (Dock.Alive) { Dock.Alive = false; silent = 0; }
        else if (++silent > (calm > 0 ? 160 : 40)) Native.Die(); // hung for 20 seconds: a dead bar must not sit there blocking the mouse
        if (Taskbar.Real() != IntPtr.Zero) Watch();
        // While Explorer restarts there must be no taskbar window but its own.
        if (Taskbar.Real() == IntPtr.Zero) { if (Own != IntPtr.Zero) { DestroyWindow(Own); Own = IntPtr.Zero; } return; }
        if (Own == IntPtr.Zero)
        {
            Own = CreateWindowEx(0x08000088, "Shell_TrayWnd", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            if (Own != IntPtr.Zero) { Front(); SendNotifyMessage((IntPtr)0xFFFF, Native.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); } // asks every app to announce its icon again
        }
        else if (Native.FindWindow("Shell_TrayWnd", null) != Own) Front();
    }
    static void Front() { Native.SetWindowPos(Own, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        bool copy = m == 0x4A;
        if (!copy && m != 0x111 && (m < 0x400 || m >= 0x8000)) return DefWindowProc(h, m, w, l);
        IntPtr r = IntPtr.Zero, real = Taskbar.Real();
        if (real != IntPtr.Zero) SendMessageTimeout(real, m, w, l, 2, 3000, out r);
        if (copy) try
        {
            var d = (COPYDATA)Marshal.PtrToStructure(l, typeof(COPYDATA));
            if (d.kind == (IntPtr)1 && d.size >= 32 && d.size < 65536)
            {
                var b = new byte[d.size]; Marshal.Copy(d.data, b, 0, b.Length);
                bool pic; TrayIcon t;
                lock (Icons) t = Read(b, Icons, out pic);
                if (t != null && pic) t.Image = t.HIcon == 0 ? null : Copy((IntPtr)(int)t.HIcon); // the handle is only sure to live during this call
                if (t != null) r = (IntPtr)1; // Explorer refuses an icon it already has; the app would then never tell us its version
                if (Changed != null) Changed();
            }
        }
        catch (Exception e) { App.Log(e); }
        return r;
    }
    static ImageSource Copy(IntPtr icon)
    {
        try { var s = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; }
        catch (Exception) { return null; } // the app already threw its icon away
    }

    // The message is a signature, a verb and a NOTIFYICONDATA with 32-bit handles.
    public static TrayIcon Read(byte[] b, List<TrayIcon> all, out bool picture)
    {
        picture = false;
        Func<int, uint> at = o => o + 4 <= b.Length ? BitConverter.ToUInt32(b, o) : 0;
        if (at(0) != 0x34753423) return null;
        uint verb = at(4), hwnd = at(12), id = at(16), flags = at(20);
        var guid = Guid.Empty;
        if ((flags & 0x20) != 0 && b.Length >= 960) { var g = new byte[16]; Buffer.BlockCopy(b, 944, g, 0, 16); guid = new Guid(g); }
        if (guid.ToString().StartsWith("7820ae7")) return null; // Windows' own volume, network and battery icons
        var t = all.FirstOrDefault(i => guid != Guid.Empty && i.Guid == guid || i.Hwnd == hwnd && i.Id == id);
        if (verb == 2) { all.Remove(t); return null; }
        if (verb == 4) { if (t != null) t.Version = at(808); return null; }
        if (verb > 1) return null;
        if (t == null) all.Add(t = new TrayIcon());
        t.Hwnd = hwnd; t.Id = id; if (guid != Guid.Empty) t.Guid = guid;
        if ((flags & 1) != 0) t.Callback = at(24);
        if ((flags & 2) != 0) { t.HIcon = at(28); picture = true; }
        if ((flags & 4) != 0 && b.Length >= 288) t.Tip = Encoding.Unicode.GetString(b, 32, 256).Split('\0')[0];
        if ((flags & 8) != 0 && (at(292) & 1) != 0) t.Hidden = (at(288) & 1) != 0;
        return t;
    }

    public static List<TrayIcon> Live()
    {
        lock (Icons) { Icons.RemoveAll(i => !IsWindow((IntPtr)(int)i.Hwnd)); return Icons.Where(i => !i.Hidden && i.Image != null).ToList(); }
    }
    public static void Click(TrayIcon t, bool right)
    {
        uint pid; IntPtr h = (IntPtr)(int)t.Hwnd;
        GetWindowThreadProcessId(h, out pid); AllowSetForegroundWindow(pid); // lets the app show its window or menu in front
        Native.POINT p; Native.GetCursorPos(out p);
        var send = right ? new List<uint> { 0x204, 0x205 } : new List<uint> { 0x201, 0x202 };
        if (t.Version >= 3) send.Add(right ? 0x7Bu : 0x400u);
        foreach (var m in send)
            if (t.Version >= 4) SendNotifyMessage(h, t.Callback, (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)), (IntPtr)(int)((t.Id << 16) | m));
            else SendNotifyMessage(h, t.Callback, (IntPtr)(int)t.Id, (IntPtr)(int)m);
    }
}

public class TrayPanel : GlassPanel
{
    readonly WrapPanel grid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock count = Dock.Text("", 13, false, "SubBrush");
    string shown;

    public TrayPanel(Dock d, Settings s) : base(d, s, "Electron tray", 316, 130 + 58 * Math.Max(1, Math.Min(6, (Tray.Live().Count + 4) / 5)))
    {
        var head = new DockPanel { Margin = new Thickness(4, 0, 4, 10) };
        DockPanel.SetDock(count, System.Windows.Controls.Dock.Right); head.Children.Add(count); head.Children.Add(Dock.Text("App tray", 16, true, "TextBrush"));
        Row(Body, head, 0, Auto);
        Row(Body, new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, 1, Star);
        Row(Body, Btn("Show the Windows tray", "Show the Windows tray for 8 seconds", delegate { Close(); D.Peek(); }), 2, Auto);
        Action changed = delegate { Dispatcher.BeginInvoke((Action)Draw); };
        Tray.Changed += changed; Closed += delegate { Tray.Changed -= changed; };
        Draw();
    }
    void Draw()
    {
        var l = Tray.Live();
        string now = string.Join("|", l.Select(i => i.Hwnd + "," + i.Id + "," + i.HIcon + "," + i.Tip));
        if (now == shown) return; // some apps refresh their icon many times a second
        shown = now; count.Text = l.Count + (l.Count == 1 ? " app" : " apps");
        grid.Children.Clear();
        if (l.Count == 0) grid.Children.Add(Dock.Text("No apps in the tray right now", 13, false, "SubBrush"));
        foreach (var x in l)
        {
            var t = x; string name = t.Tip.Trim() == "" ? AppOf(t) : t.Tip.Trim();
            var im = new Image { Source = t.Image, Width = 20, Height = 20 }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            var host = new Grid { Width = 40, Height = 38 }; host.Children.Add(im);
            var b = Btn(host, name, delegate { Close(); Tray.Click(t, false); });
            b.Margin = new Thickness(1); b.Padding = new Thickness(6, 8, 6, 8); b.ToolTip = name;
            if (S.Magnify) Pop.Hover(b, new Pop(im, host, 24, false), S.Grow() * .7);
            b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Tray.Click(t, true); };
            grid.Children.Add(b);
        }
    }
    static string AppOf(TrayIcon t)
    {
        string exe = Native.Identify((IntPtr)(int)t.Hwnd).Exe;
        return exe == "" ? "Unnamed app" : System.IO.Path.GetFileNameWithoutExtension(exe);
    }
}
