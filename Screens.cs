using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Threading;
using Rect = System.Windows.Rect;

// A bar on every screen. The first one, on the main screen, looks after what they share:
// the settings, music, weather, updates and the Windows taskbar.
public class Mon { public string Id; public Rectangle R; public bool First; }

public partial class Dock
{
    public static readonly List<Dock> All = new List<Dock>();
    public static Func<List<Mon>> Screens = () => System.Windows.Forms.Screen.AllScreens.Select(s => new Mon { Id = s.DeviceName, R = s.Bounds, First = s.Primary }).ToList();
    readonly Dock main; readonly string screen; // null for the first one
    Rectangle scr; public bool gone; IntPtr hook1, hook2;
    public Rect Area; // its screen, in WPF's units
    Dock Main { get { return main ?? this; } }
    bool Leads { get { return All.FirstOrDefault(d => d.away == 0) == this; } } // one of the bars in sight asks for all of them

    void Measure(double dpi)
    {
        var all = Screens(); var m = main == null ? all.FirstOrDefault(x => x.First) : all.FirstOrDefault(x => x.Id == screen);
        if (m != null) scr = m.R; // none while the screens are being switched: the news of the next ones is on its way
        Area = new Rect(scr.X / dpi, scr.Y / dpi, scr.Width / dpi, scr.Height / dpi);
    }
    public bool Covers(Native.RECT r) { return r.L <= scr.Left && r.T <= scr.Top && r.R >= scr.Right && r.B >= scr.Bottom; } // fills this whole screen
    public static Dock At(double x, double y) { return All.OrderBy(d => Math.Max(0, Math.Max(d.scr.Left - x, x - d.scr.Right + 1)) + Math.Max(0, Math.Max(d.scr.Top - y, y - d.scr.Bottom + 1))).FirstOrDefault(); } // the nearest: a bar on its way out is just past the edge
    public static void Summon(string what) // the Windows key: where a panel is open already, or else where the mouse is
    {
        if (what == "instead") // Windows' own menu was about to come up: open ours, also when it is open already
        {
            what = "start"; var d = All.FirstOrDefault(x => x.panel != null && !x.panel.Leaving && x.panelKind == what);
            if (d != null) { Native.TakeFocus(new System.Windows.Interop.WindowInteropHelper(d.panel).Handle); return; }
        }
        Native.POINT p; Native.GetCursorPos(out p);
        (All.FirstOrDefault(d => d.panel != null && !d.panel.Leaving) ?? At(p.X, p.Y)).Toggle(what);
    }
    void Spread() // screens may have come or gone
    {
        var ids = Screens().Where(m => !m.First).Select(m => m.Id).ToList();
        foreach (var d in All.Skip(1).Where(d => !ids.Contains(d.screen)).ToList()) d.Retire();
        foreach (var id in ids.Where(id => All.All(d => d.screen != id)).ToList()) new Dock(S, this, id).Show();
    }
    void Everywhere() { Spread(); foreach (var d in All.ToList()) d.Apply(); }
    void Retire()
    {
        gone = true; All.Remove(this); Leave();
        foreach (var p in new[] { panel, kept }) if (p != null) { p.Keep = false; p.Close(); }
        preview.Close(); Close();
    }
    void Ended() // the window is gone, also when Electron ends: nothing may touch it any more
    {
        Flush(); gone = true; liquid.Glass = null; liquid.Dye(null); Native.UnhookWinEvent(hook1); Native.UnhookWinEvent(hook2);
        foreach (var t in new[] { beat, save, settled, warm, linger, dwell, retry, noted, updates, fresh }) t.Stop();
    }

    bool Covers(IntPtr h) { Native.RECT r; return Native.GetWindowRect(h, out r) && r.L <= scr.Left && r.T <= scr.Top && r.R >= scr.Right && r.B >= scr.Bottom; }
    bool Fills(IntPtr h) // a game or a video that wants this whole screen for itself
    {
        Native.RECT w, c; var o = new Native.POINT();
        return !Native.IsZoomed(h) && Native.GetWindowRect(h, out w) && Painted.GetClientRect(h, out c) && Painted.ClientToScreen(h, ref o) && Whole(scr, w, new Native.RECT { L = o.X, T = o.Y, R = o.X + c.R, B = o.Y + c.B }, Native.GetWindowLong(h, -16));
    }
    // An ordinary window may be just as large as the screen, now that no space is kept free for a taskbar. It still has its frame, so what is inside does not fit the screen exactly.
    internal static bool Whole(Rectangle s, Native.RECT w, Native.RECT inside, int style)
    {
        if (w.L > s.Left || w.T > s.Top || w.R < s.Right || w.B < s.Bottom) return false;
        return (style & 0xC40000) != 0xC40000 || Math.Abs(inside.L - s.Left) + Math.Abs(inside.T - s.Top) + Math.Abs(inside.R - s.Right) + Math.Abs(inside.B - s.Bottom) < 4;
    }
    bool Here(IntPtr h) // is this window on our screen?
    {
        Native.RECT r; if (All.Count < 2) return true;
        return Covers(h) || Native.GetWindowRect(h, out r) && scr.Contains((r.L + r.R) / 2, (r.T + r.B) / 2);
    }
}
