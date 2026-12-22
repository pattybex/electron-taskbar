using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

public class GroupApp { public string Id { get; set; } public string Name { get; set; } }
public class AppGroup
{
    public string Name { get; set; }
    public List<GroupApp> Apps { get; set; }
    public AppGroup() { Name = ""; Apps = new List<GroupApp>(); }
}

public class Settings : INotifyPropertyChanged
{
    public string Style { get; set; }
    public string Accent { get; set; }
    public string Layout { get; set; }
    public string Position { get; set; }
    public double Opacity { get; set; }
    public double Blur { get; set; }
    public double IconSize { get; set; }
    public double Radius { get; set; }
    public double Gap { get; set; }
    public bool Tiles { get; set; }
    public string HoverFx { get; set; } // Calm, Bouncy, Glow, Off
    public string LaunchStyle { get; set; } // Water drop, Zoom, Ripple, Off
    public string PanelFx { get; set; } // Rise, Fade, Spring, Side, Off
    [ScriptIgnore] public bool Magnify { get { return HoverFx != "Off"; } }
    [ScriptIgnore] public bool LaunchFx { get { return LaunchStyle != "Off"; } }
    public double Grow() { return HoverFx == "Bouncy" ? .7 : HoverFx == "Calm" ? .34 : 0; }
    public bool Liquid { get; set; }
    public bool AiBars { get; set; } // plan usage on the Claude widget
    public bool ShowSearch { get; set; }
    public List<string> Widgets { get; set; } // ids, left to right; see Dock.Make
    public bool ReplaceTaskbar { get; set; }
    public string City { get; set; }
    public List<string> Pins { get; set; } // .lnk or .exe path, or shell:AppsFolder\<app id>

    public bool WinKey { get; set; }
    public bool AutoHide { get; set; } // out of the way while an app is in use

    public List<AppGroup> Groups { get; set; } // null until the first app scan fills it
    public Dictionary<string, List<string>> Events { get; set; } // yyyy-MM-dd to texts

    public event PropertyChangedEventHandler PropertyChanged;
    public static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public Settings() { ResetLook(); ShowSearch = ReplaceTaskbar = WinKey = AiBars = AutoHide = true; Widgets = new List<string> { "system", "media", "weather", "tray", "quick", "clock" }; City = ""; Events = new Dictionary<string, List<string>>(); }

    public void ResetLook()
    {
        Style = "Glass"; Accent = "#34C759"; Layout = "Floating"; Position = "Bottom";
        Opacity = 45; Blur = 24; IconSize = 30; Radius = 18; Gap = 6; Tiles = Liquid = true; HoverFx = "Calm"; LaunchStyle = "Water drop"; PanelFx = "Rise";
        Notify();
    }
    public void Notify() { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); }

    static double Clamp(double v, double lo, double hi) { return double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v)); }
    public static Settings Parse(string json)
    {
        var s = new JavaScriptSerializer().Deserialize<Settings>(json) ?? new Settings();
        s.Opacity = Clamp(s.Opacity, 0, 100); s.Blur = Clamp(s.Blur, 0, 60); s.IconSize = Clamp(s.IconSize, 18, 56);
        s.Radius = Clamp(s.Radius, 0, 36); s.Gap = Clamp(s.Gap, 0, 24);
        if (!json.Contains("\"Widgets\"")) // saved by a version that had one switch per widget
            foreach (var old in new[] { "System system", "Media media", "Quick tray", "Quick quick", "Clock clock" })
                if (json.Contains("\"Show" + old.Split(' ')[0] + "\":false")) s.Widgets.Remove(old.Split(' ')[1]);
        if (!json.Contains("\"HoverFx\"")) // saved before there was a choice of animations, music with time left, or AI usage
        {
            if (json.Contains("\"Magnify\":false")) s.HoverFx = "Off";
            if (json.Contains("\"LaunchFx\":false")) s.LaunchStyle = "Off";
            if (s.Widgets != null)
            {
                int i = s.Widgets.IndexOf("media"); if (i >= 0) s.Widgets[i] = "playing";
                i = s.Widgets.IndexOf("tray"); if (!s.Widgets.Contains("ai")) s.Widgets.Insert(i < 0 ? s.Widgets.Count : i, "ai");
            }
        }
        s.Widgets = (s.Widgets ?? new List<string>()).Where(w => !string.IsNullOrEmpty(w)).Distinct().ToList();
        if (s.City == null) s.City = "";
        if (s.Events == null) s.Events = new Dictionary<string, List<string>>();
        if (s.Groups != null) { s.Groups.RemoveAll(g => g == null || g.Apps == null); foreach (var g in s.Groups) g.Apps.RemoveAll(a => a == null || a.Id == null); }
        try { ColorConverter.ConvertFromString(s.Accent); } catch { s.Accent = "#34C759"; }
        return s;
    }
    public static Settings Load()
    {
        Settings s = null;
        if (File.Exists(FilePath))
            try { s = Parse(File.ReadAllText(FilePath)); }
            catch { File.Copy(FilePath, FilePath + ".bad", true); }
        if (s == null) s = new Settings();
        if (s.Pins == null) s.Pins = ImportPins();
        return s;
    }
    public void Save()
    {
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
    }
    static List<string> ImportPins()
    {
        var pins = new List<string>();
        string src = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        string dst = Directory.CreateDirectory(Path.Combine(Dir, "pins")).FullName;
        if (Directory.Exists(src))
            foreach (var f in Directory.GetFiles(src, "*.lnk"))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                File.Copy(f, to, true);
                pins.Add(to);
            }
        return pins;
    }
}

public class AppItem // one icon on the dock: a pin, its windows, or both
{
    public string Pin, Name, Exe = "", Aumid = "";
    public List<Win> Windows = new List<Win>();
    public Button Tile; public Border Dot; public Image Icon; public Pop Pop;

    public static AppItem FromPin(string p)
    {
        var a = new AppItem { Pin = p, Name = Path.GetFileNameWithoutExtension(p) };
        if (p.StartsWith("shell:"))
        {
            string id = p.Substring(p.IndexOf('\\') + 1), exe = Native.AppPath(id);
            if (exe != null) a.Exe = exe; else a.Aumid = id;
            var known = Apps.Find(p, ""); if (known != null) a.Name = known.Name;
        }
        else if (p.StartsWith("steam:")) { var known = Apps.Find(p, ""); if (known != null) a.Name = known.Name; }
        else if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { a.Aumid = Native.FileAumid(p); a.Exe = Native.FileTarget(p); }
        else a.Exe = p;
        return a;
    }
    public bool Matches(string exe, string aumid)
    {
        if (Aumid != "" && aumid != "") return string.Equals(Aumid, aumid, StringComparison.OrdinalIgnoreCase);
        if (Aumid == "Microsoft.Windows.Explorer") return exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase);
        return Exe != "" && string.Equals(Exe, exe, StringComparison.OrdinalIgnoreCase);
    }
    public static List<AppItem> Group(IEnumerable<AppItem> pins, IEnumerable<Win> wins)
    {
        var items = pins.ToList();
        foreach (var w in wins)
        {
            var it = items.FirstOrDefault(i => i.Matches(w.Exe, w.Aumid));
            if (it == null) items.Add(it = new AppItem { Exe = w.Exe, Aumid = w.Aumid });
            it.Windows.Add(w);
        }
        return items;
    }
}

public partial class Dock : Window
{
    readonly Settings S;
    readonly Grid bar = new Grid { VerticalAlignment = VerticalAlignment.Center }; readonly LiquidBar liquid = new LiquidBar();
    readonly Border tint = new Border();
    readonly StackPanel apps = new StackPanel { Orientation = Orientation.Horizontal };
    readonly StackPanel widgets = new StackPanel { Orientation = Orientation.Horizontal };
    readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    List<AppItem> items = new List<AppItem>();
    string signature = "";
    IntPtr hwnd, lastActive;
    uint taskbarCreated, appbarMsg;
    bool registered, placing, peeking;
    DateTime peekUntil;
    ContextMenu menu;
    Window settingsWin;
    readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
    long pIdle, pTotal; int tick; readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

    public Dock(Settings s)
    {
        S = s; preview = new Preview(this, s);
        Title = "Electron"; WindowStyle = WindowStyle.None; Background = Brushes.Transparent; // see-through by way of Native.SeeThrough
        ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false; UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
        var row = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(widgets, System.Windows.Controls.Dock.Right);
        row.Children.Add(apps); row.Children.Add(widgets);
        bar.Children.Add(liquid); bar.Children.Add(tint); tint.Child = row;
        // Shrinks everything instead of running off screen when many apps are open.
        Content = fit = new Viewbox { Child = bar, StretchDirection = StretchDirection.DownOnly, RenderTransform = new TransformGroup { Children = { squeeze, shift } } };
        ContentRendered += delegate { if (!down) Slide(false, null); };
        linger.Tick += delegate { if (Busy()) idle = 0; else if (++idle > 2) { idle = 0; linger.Stop(); Look(); } };
        apps.MouseMove += delegate(object o, MouseEventArgs e) { Wave(e.GetPosition(apps).X); };
        apps.MouseLeave += delegate { Wave(-9999); };
        bar.MouseMove += delegate(object o, MouseEventArgs e) // the outline makes room for the icons, and swells a little for widgets
        { if (S.Liquid && carried == null) liquid.Aim(e.GetPosition(bar).X, S.IconSize * 1.15, apps.IsMouseOver && !searchTile.IsMouseOver ? S.IconSize * S.Grow() * 1.4 + 5 : 5); };
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        settle.Tick += delegate { settle.Stop(); if (!bar.IsMouseOver && slide.X == slide.To && carried == null && moves.Count == 0) Room(false); };
        bar.MouseEnter += delegate { settle.Stop(); Room(true); };
        bar.MouseLeave += delegate { liquid.Aim(0, 1, 0); settle.Stop(); settle.Start(); };
        bar.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (S.Liquid) liquid.Splash(e.GetPosition(bar).X, S.HoverFx == "Bouncy" ? -330 : -170); };
        bar.MouseRightButtonUp += delegate { OpenMenu(bar, SettingsEntries()); };
        CarrySetup();
        SourceInitialized += OnReady;
        save.Tick += delegate { save.Stop(); Apply(); Save(); };
        SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke((Action)Apply); };
        SystemEvents.UserPreferenceChanged += delegate(object o, UserPreferenceChangedEventArgs e)
        { if (e.Category == UserPreferenceCategory.Desktop) Dispatcher.BeginInvoke((Action)Paint); };
    }

    void OnReady(object o, EventArgs e)
    {
        hwnd = new WindowInteropHelper(this).Handle;
        Native.SeeThrough(hwnd, false);
        taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        appbarMsg = Native.RegisterWindowMessage("ElectronAppbar");
        var src = HwndSource.FromHwnd(hwnd); src.AddHook(Hook);
        src.CompositionTarget.BackgroundColor = Colors.Transparent;
        Apply();
        heard = delegate(IntPtr k, uint ev, IntPtr h, int obj, int child, uint th, uint tm) { Look(); if (away == 0) Tick(); };
        Native.SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2); // another app came to the front
        Native.SetWinEventHook(0x16, 0x17, IntPtr.Zero, heard, 0, 0, 2); // minimised or back again
        beat.Tick += delegate { Tick(); };
        beat.Start();
        Tick();
        Save();
    }

    IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == taskbarCreated && Taskbar.Real() != realBar) { realBar = Taskbar.Real(); registered = false; Dispatcher.BeginInvoke((Action)Apply); } // Explorer restarted
        else if (m == 0x200 && Tucked) Dispatcher.BeginInvoke((Action)Reveal);
        else if (m == 0x84 && preview.IsVisible) // the empty space above the bar lets the mouse through to the preview behind it
        {
            Native.RECT r; Native.GetWindowRect(h, out r); int y = (short)(l.ToInt32() >> 16) - r.T;
            if (y < stripTop || y >= stripBottom) { handled = true; return (IntPtr)(-1); }
        }
        else if (m == appbarMsg && w.ToInt32() == 1 && !placing) Dispatcher.BeginInvoke((Action)Place);
        return IntPtr.Zero;
    }

    IntPtr realBar = Taskbar.Real(); // our tray sends the same message without Explorer having restarted

    public void Save()
    {
        try { S.Save(); }
        catch (Exception ex) { MessageBox.Show("Could not save your settings next to Electron.exe.\n" + ex.Message, "Electron"); }
    }

    // ---------- look ----------
    public static SolidColorBrush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

    void Apply()
    {
        bool light = S.Style == "White";
        var r = Application.Current.Resources;
        double tile = S.IconSize + 14;
        r["TextBrush"] = B(light ? "#1A1A1E" : "#FFFFFF");
        r["SubBrush"] = B(light ? "#99000000" : "#A6FFFFFF");
        r["TrackBrush"] = B(light ? "#26000000" : "#33FFFFFF");
        r["TileBrush"] = B(!S.Tiles ? "#01000000" : light ? "#73FFFFFF" : S.Style == "Black" ? "#FF1B1B1D" : "#59000000");
        r["TileStroke"] = B(!S.Tiles ? "#00000000" : light ? "#14000000" : "#14FFFFFF");
        r["AccentBrush"] = B(S.Accent);
        r["AccentSoft"] = B("#66" + S.Accent.TrimStart('#'));
        r["CardBrush"] = B(light ? "#66FFFFFF" : "#40000000");
        r["CardStroke"] = B(light ? "#1F000000" : "#1FFFFFFF");
        r["HoverBrush"] = B(light ? "#1F000000" : "#2BFFFFFF");
        r["TileRadius"] = new CornerRadius(Math.Max(0, S.Radius - 6));
        r["TileHover"] = B(S.Liquid && !S.Tiles ? "#00FFFFFF" : "#FFFFFFFF"); // the liquid edge already shows what is under the mouse
        Pop.Loose = liquid.Loose = S.HoverFx == "Bouncy";
        liquid.Radius = S.Radius; liquid.Down = S.Position == "Top";
        tint.Padding = new Thickness(3, 6, 3, 6);
        bar.Height = tile + 14;
        liquid.Edge = light ? (Brush)B("#CCFFFFFF") : Goo.Ice(new LinearGradientBrush(Color.FromArgb(0x80, 255, 255, 255), Color.FromArgb(0x1F, 255, 255, 255), 90));
        Color c = (Color)ColorConverter.ConvertFromString(light ? "#FFFFFF" : S.Style == "Midnight" ? "#0A1030" : S.Style == "Black" ? "#000000" : "#101014");
        c.A = (byte)(S.Opacity * 2.55);
        r["TintBrush"] = liquid.Tint = Goo.Ice(new SolidColorBrush(c)); liquid.Lay();
        WinKey.Enabled = S.WinKey;

        peeking = false; peekUntil = DateTime.MinValue; greet = DateTime.Now.AddSeconds(3);
        if (S.ReplaceTaskbar) Taskbar.Hide(); else Taskbar.Restore();
        made.Clear(); BuildWidgets();
        foreach (var a in items) a.Tile = null; // sizes may have changed: make every tile again
        startTile = null; signature = "";
        Place();
        Tick();
    }

    void Place()
    {
        placing = true;
        // shortcut: primary monitor only, add one Dock per screen when someone needs more
        var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        int thick = (int)Math.Ceiling((bar.Height + S.Gap * 2) * dpi);
        var d = new Native.APPBARDATA { hWnd = hwnd, msg = appbarMsg, edge = S.Position == "Top" ? 1u : 3u };
        d.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(d);
        bool reserve = !S.AutoHide || peeking; // a bar that hides takes no space from other windows
        if (!reserve) Leave(); else if (!registered) { Native.SHAppBarMessage(0, ref d); registered = true; }
        d.rc.L = scr.Left; d.rc.R = scr.Right; d.rc.T = scr.Top; d.rc.B = scr.Bottom;
        if (d.edge == 1) d.rc.B = d.rc.T + thick; else d.rc.T = d.rc.B - thick;
        if (reserve)
        {
            Native.SHAppBarMessage(2, ref d);
            if (d.edge == 1) d.rc.B = d.rc.T + thick; else d.rc.T = d.rc.B - thick;
            Native.SHAppBarMessage(3, ref d);
        }
        // Extra see-through room, not reserved from other windows, for icons to jump into.
        head = S.IconSize * 2.4;
        bool top = d.edge == 1; int room = (int)(head * dpi), y = top ? d.rc.T : d.rc.T - room;
        BarTop = d.rc.T / dpi; BarHeight = thick / dpi;
        fit.Margin = top ? new Thickness(0, 0, 0, head) : new Thickness(0, head, 0, 0);
        Width = scr.Width / dpi; Height = (thick + room) / dpi; Left = d.rc.L / dpi; Top = y / dpi;
        Native.SetWindowPos(hwnd, (IntPtr)(-1), d.rc.L, y, d.rc.R - d.rc.L, thick + room, 0x10);
        bar.Width = S.Layout == "Full width" ? Width - S.Gap * 2 : double.NaN;
        stripTop = top ? 0 : room; stripBottom = stripTop + thick; Room(bar.IsMouseOver || slide.X != 0); Put();
        placing = false;
        Dispatcher.BeginInvoke((Action)Paint, DispatcherPriority.Loaded);
    }

    // ---------- coming up and going down ----------
    readonly Spring slide = new Spring(1); bool down; Action after; // slide: 1 is past the edge of the screen, 0 in place
    readonly TranslateTransform shift = new TranslateTransform(); readonly ScaleTransform squeeze = new ScaleTransform();
    void Slide(bool away, Action then)
    {
        down = away; after = then; slide.To = away ? 1 : 0; Room(true); Loop.Run(Slip);
    }
    void Put()
    {
        bool top = S.Position == "Top"; fit.RenderTransformOrigin = new Point(.5, top ? 0 : 1);
        shift.Y = (top ? -1 : 1) * slide.X * (BarHeight + 8); squeeze.ScaleX = squeeze.ScaleY = 1 - .14 * Goo.Clamp(slide.X);
    }
    bool Slip(double dt)
    {
        bool busy = false;
        if (!SystemParameters.ClientAreaAnimation) { slide.X = slide.To; slide.V = 0; }
        else for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = slide.Step(dt / n, down ? 420 : 260, down ? 34 : Pop.Loose ? 17 : 23);
        if (down && slide.X > .98) { busy = false; slide.X = 1; slide.V = 0; }
        Put();
        if (busy) return true;
        if (!down) Room(bar.IsMouseOver);
        if (after != null) { var a = after; after = null; a(); }
        return false;
    }
    void Vanish() { Hide(); Native.Trim(); }

    // ---------- out of the way ----------
    int away, idle; // 0: here, 1: tucked behind the edge of the screen until the mouse touches it, 2: gone, for full-screen games and videos
    bool Tucked { get { return away == 1 && slide.X == 1; } }
    DateTime greet; Native.WinEvent heard; // the delegate must stay referenced while hooked
    readonly DispatcherTimer linger = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; // only runs while the bar is up over an app
    void Look() // where should the bar be now?
    {
        IntPtr fg = Native.GetForegroundWindow(); int want = Wish(fg, Native.Class(fg));
        if (want == 1 && away == 0 && (linger.IsEnabled || Busy())) { linger.Start(); return; }
        idle = 0; linger.Stop(); if (want != away) Go(want);
    }
    int Wish(IntPtr fg, string cls)
    {
        Native.RECT r; var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds; bool system = Array.IndexOf(shell, cls) >= 0;
        // A maximised window covers the whole screen too, now that no space is kept free; games are not maximised but simply that large.
        if (!system && Native.GetWindowRect(fg, out r) && r.L <= scr.Left && r.T <= scr.Top && r.R >= scr.Right && r.B >= scr.Bottom && !Native.IsZoomed(fg)) return 2;
        if (!S.AutoHide || cls == "Progman" || cls == "WorkerW" || fg != hwnd && Native.Mine(fg)) return 0;
        if (!system && fg != hwnd && fg != IntPtr.Zero && !Native.IsIconic(fg)) return 1;
        return Native.Windows().Any(w => !Native.IsIconic(w.H)) ? 1 : 0; // Alt+Tab and the like: stay as we are
    }
    bool Busy() // something on it is still in use
    {
        if (panel != null || carried != null || peeking || preview.IsVisible || menu != null && menu.IsOpen || DateTime.Now < greet) return true;
        Native.POINT p; Native.RECT r; Native.GetCursorPos(out p); Native.GetWindowRect(hwnd, out r);
        return p.Y >= r.T + stripTop && p.Y < r.T + stripBottom;
    }
    void Go(int to)
    {
        away = to; beat.Interval = TimeSpan.FromMilliseconds(to == 0 ? 500 : 1000);
        if (to == 0) { if (!IsVisible) Show(); UpdateWidgets(); Slide(false, null); return; }
        preview.Leave();
        if (to == 2) { if (panel != null) panel.Close(); Slide(true, Vanish); return; } // no drawing, no polling, memory handed back, one cheap look per second
        if (!IsVisible) Show();
        Slide(true, delegate { Room(false); GC.Collect(); }); // tidy up now, while nobody is looking, and not during an animation
    }
    void Reveal()
    {
        if (!Tucked) return;
        Go(0); linger.Start(); // goes away again once the mouse has left
        Native.POINT p; Native.GetCursorPos(out p);
        if (S.Liquid) liquid.Splash(bar.PointFromScreen(new Point(p.X, p.Y)).X, 260);
    }
    void Quit() { beat.Stop(); if (IsVisible) Slide(true, Application.Current.Shutdown); else Application.Current.Shutdown(); }

    int stripTop, stripBottom;
    int roomTop = -1, roomBottom = -1;
    void Room(bool on)
    {
        int a = on ? 0 : stripTop, b = on ? 0 : stripBottom;
        if (Tucked) { if (S.Position == "Top") b = (a = stripTop) + 1; else a = (b = stripBottom) - 1; } // one line of pixels at the very edge, which feels for the mouse
        if (a != roomTop || b != roomBottom) Native.Strip(hwnd, roomTop = a, roomBottom = b);
    } // the space above the bar only exists while icons may jump into it, so clicks there reach the app behind
    public void Front() { Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    // Glass: nothing but the wallpaper can sit behind a docked bar, so blur a crop of it once
    // instead of paying for live blur.
    void Paint()
    {
        string path = Native.Wallpaper();
        if (S.Style == "Black" || bar.ActualWidth < 1) { liquid.Fill = null; liquid.Draw(); return; }
        try
        {
            int bw = (int)bar.ActualWidth, bh = (int)bar.ActualHeight;
            var rt = new RenderTargetBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32);
            if (path == null) // plain desktop colour
            {
                uint k0 = Native.GetSysColor(1);
                if (S.Liquid) { liquid.Fill = Goo.Ice(new SolidColorBrush(Color.FromRgb((byte)k0, (byte)(k0 >> 8), (byte)(k0 >> 16)))); liquid.Draw(); return; } // same look, a third of the drawing time
                var flat = new byte[bw * bh * 4];
                for (int i = 0; i < flat.Length; i += 4) { flat[i] = (byte)(k0 >> 16); flat[i + 1] = (byte)(k0 >> 8); flat[i + 2] = (byte)k0; }
                Pour(Glass.Make(flat, bw, bh, S.Radius, 0, !S.Liquid));
                return;
            }
            var img = new BitmapImage();
            img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            img.DecodePixelWidth = 1280; img.UriSource = new Uri(path); img.EndInit();
            var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            double sw = scr.Width / dpi, sh = scr.Height / dpi;
            double k = Math.Max(sw / img.Width, sh / img.Height), w = img.Width * k, h = img.Height * k;
            var at = bar.TranslatePoint(new Point(0, 0), fit) + VisualTreeHelper.GetOffset(fit); // where it rests, also while it is still coming up
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
                dc.DrawImage(img, new Rect((sw - w) / 2 - at.X, (sh - h) / 2 - at.Y - Top, w, h));
            rt.Render(v);
            var px = new byte[bw * bh * 4];
            rt.CopyPixels(px, bw * 4, 0);
            Pour(Glass.Make(px, bw, bh, S.Radius, S.Blur, !S.Liquid));
        }
        catch (Exception) { liquid.Fill = null; liquid.Draw(); } // unreadable wallpaper: the tint alone still works
    }
    void Pour(BitmapSource glass) // mirrored past its edges, for when the outline swells
    {
        liquid.Fill = Goo.Ice(new ImageBrush(glass) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, bar.ActualWidth, bar.ActualHeight), TileMode = TileMode.FlipXY });
        liquid.Draw();
    }

    // ---------- tiles ----------
    readonly Viewbox fit; double head;
    public double BarTop, BarHeight;
    readonly List<KeyValuePair<Button, Pop>> pops = new List<KeyValuePair<Button, Pop>>();
    void Wave(double x) // icons swell with their distance to the mouse
    {
        if (!S.Magnify) return;
        double w = S.IconSize + 20;
        foreach (var p in pops)
        {
            double off = x - p.Key.TranslatePoint(new Point(p.Key.ActualWidth / 2, 0), apps).X, near = Math.Exp(-off * off / (w * w * 1.1));
            p.Value.Aim(near < .02 ? 0 : near, Math.Max(-1, Math.Min(1, off / w)), S.Grow() * (p.Key == startTile ? .6 : 1)); // the white plate is bigger than an icon to begin with
            System.Windows.Controls.Panel.SetZIndex(p.Key, (int)(near * 100)); // the biggest icon is in front
        }
    }
    Pop AddPop(Button tile, Grid host, FrameworkElement icon)
    {
        var p = new Pop(icon, host, S.IconSize, S.Position == "Top");
        pops.Add(new KeyValuePair<Button, Pop>(tile, p));
        ToolTipService.SetVerticalOffset(tile, (S.Position == "Top" ? 1 : -1) * S.IconSize * (S.Magnify ? 1 : 0));
        return p;
    }
    Button Tile(object content, string name, Action click)
    {
        double h = S.IconSize + 14;
        var b = new Button { Content = content, Height = h, MinWidth = h, ToolTip = name, Style = (Style)Application.Current.Resources["Tile"] };
        AutomationProperties.SetName(b, name);
        if (S.Position == "Top") ToolTipService.SetPlacement(b, PlacementMode.Bottom);
        if (click != null) b.Click += delegate { click(); };
        return b;
    }
    public static TextBlock Text(string t, double size, bool bold, string brush)
    {
        var x = new TextBlock { Text = t, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        x.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return x;
    }
    public static TextBlock Glyph(string g, double size)
    {
        var x = Text(g, size, false, "TextBrush");
        x.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); x.Margin = new Thickness(6, 0, 6, 0);
        return x;
    }

    ImageSource IconFor(AppItem a)
    {
        int px = (int)Math.Max(48, S.IconSize * 2); // twice the size: smooth when it grows, without costly rescaling
        string key = px + "|" + (a.Pin ?? "") + "|" + a.Exe + "|" + a.Aumid;
        ImageSource i;
        if (icons.TryGetValue(key, out i)) return i;
        var known = a.Pin != null ? Apps.Find(a.Pin, "") : null;
        if (known == null && a.Pin != null && a.Pin.StartsWith("steam:")) return null; // app list still loading
        i = (known != null ? Apps.LoadIcon(known) : Native.Icon(a.Pin, px))
            ?? (a.Aumid != "" ? Native.Icon(@"shell:AppsFolder\" + a.Aumid, px) : null)
            ?? Native.Icon(a.Exe, px);
        return icons[key] = i;
    }

    void BuildApps()
    {
        pops.Clear();
        if (startTile == null)
        {
            var logo = new Path2 { Fill = B("#111114"), Width = S.IconSize * .6, Height = S.IconSize * .6 };
            var mark = (FrameworkElement)logo.Shape(); var host = new Grid();
            // The white plate is part of what moves, not the button's own background, which stands still.
            var plate = new Border { Child = mark, Background = B("#F5F5F2"), Width = S.IconSize + 14, Height = S.IconSize + 14, Margin = new Thickness(-1) };
            plate.SetResourceReference(Border.CornerRadiusProperty, "TileRadius"); host.Children.Add(plate);
            startTile = Tile(host, "Start", delegate { if (S.Magnify) startPop.Kick(420); Toggle("start"); });
            startTile.Background = Brushes.Transparent; startTile.Resources["TileHover"] = startTile.Resources["TileStroke"] = Brushes.Transparent;
            startPop = AddPop(startTile, host, plate);
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Width = S.IconSize * 4.6 };
            var sg = Glyph("\uE721", S.IconSize * .5); sg.Margin = new Thickness(6, 0, 9, 0);
            sp.Children.Add(sg); sp.Children.Add(Text("Search", 13, false, "SubBrush"));
            searchTile = Tile(sp, "Search", delegate { Toggle("search"); });
        }
        else pops.Add(new KeyValuePair<Button, Pop>(startTile, startPop));
        var want = new List<Button> { startTile }; if (S.ShowSearch) want.Add(searchTile);

        foreach (var x in items)
        {
            var a = x;
            if (a.Tile != null) { want.Add(a.Tile); pops.Add(new KeyValuePair<Button, Pop>(a.Tile, a.Pop)); continue; }
            var g = new Grid { Width = S.IconSize + 12, Height = S.IconSize + 12 };
            var im = new Image { Source = IconFor(a), Width = S.IconSize, Height = S.IconSize, Margin = new Thickness(0, 0, 0, 2) };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.Linear);
            g.Children.Add(im);
            a.Dot = new Border { Height = 3, Width = 4, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
            a.Dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            g.Children.Add(a.Dot);
            a.Tile = Tile(g, NameOf(a), delegate { Activate(a); });
            a.Icon = im; a.Pop = AddPop(a.Tile, g, im);
            a.Tile.MouseEnter += delegate { if (panel == null && (menu == null || !menu.IsOpen)) preview.Point(a); };
            a.Tile.MouseLeave += delegate { preview.Away(); };
            a.Tile.MouseUp += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle) { Launch(a); e.Handled = true; }
                if (e.ChangedButton == MouseButton.Right) { OpenMenu(a.Tile, AppEntries(a)); e.Handled = true; }
            };
            want.Add(a.Tile);
        }
        // Touch only what changed: rebuilding the row while an app opens would stop every animation.
        for (int i = 0; i < want.Count; i++)
            if (i >= apps.Children.Count || apps.Children[i] != want[i]) { apps.Children.Remove(want[i]); apps.Children.Insert(i, want[i]); }
        while (apps.Children.Count > want.Count) apps.Children.RemoveAt(apps.Children.Count - 1);
    }
    Button startTile; Pop startPop;

    static string NameOf(AppItem a)
    {
        if (a.Pin != null && (!a.Pin.StartsWith("shell:") || Apps.Find(a.Pin, "") != null)) return a.Name;
        try { if (a.Exe != "" && a.Exe.IndexOf("ApplicationFrameHost") < 0) { var d = FileVersionInfo.GetVersionInfo(a.Exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d; } }
        catch (IOException) { }
        return a.Windows.Count > 0 ? a.Windows[0].Title : a.Aumid.Split('_')[0];
    }

    void Activate(AppItem a)
    {
        if (a.Windows.Count == 0) { Launch(a); return; }
        if (a.Windows.Count > 1)
        {
            preview.Ask(a); // pick one
            return;
        }
        preview.Leave();
        if (S.Magnify) a.Pop.Kick(420);
        if (a.Windows[0].H == lastActive && !Native.IsIconic(lastActive)) Native.ShowWindowAsync(lastActive, 6);
        else Focus(a.Windows[0].H);
    }
    readonly Preview preview;
    public double CentreOf(FrameworkElement at) { return at.TranslatePoint(new Point(at.ActualWidth / 2, 0), fit).X + VisualTreeHelper.GetOffset(fit).X + Left; } // where it rests, also while the bar moves
    public static void Focus(IntPtr h) { if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9); Native.SetForegroundWindow(h); }

    static string LaunchTarget(AppItem a) { return a.Pin ?? (a.Aumid.Contains("!") ? @"shell:AppsFolder\" + a.Aumid : a.Exe); }
    void Launch(AppItem a)
    {
        preview.Leave();
        if (S.LaunchFx) Fx.Launch(a.Icon, S.LaunchStyle);
        if (S.Liquid) liquid.Splash(a.Icon.TranslatePoint(new Point(a.Icon.ActualWidth / 2, 0), bar).X, 520);
        if (S.Magnify) // keeps hopping until the window is there; the dock then rebuilds this tile
        {
            int hops = 0, had = a.Windows.Count;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(620) };
            t.Tick += delegate { if (++hops > (S.HoverFx == "Bouncy" ? 9 : 2) || a.Windows.Count != had || !items.Contains(a)) t.Stop(); else a.Pop.Kick(520); };
            a.Pop.Kick(700); t.Start();
        }
        Apps.Launch(LaunchTarget(a), NameOf(a));
    }

    // ---------- menus ----------
    public static MenuItem Entry(string text, Action act)
    {
        var m = new MenuItem { Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } };
        AutomationProperties.SetName(m, text);
        m.Click += delegate { act(); };
        return m;
    }
    List<MenuItem> AppEntries(AppItem a)
    {
        var l = new List<MenuItem>();
        foreach (var x in a.Windows) { var w = x; l.Add(Entry(w.Title, delegate { Focus(w.H); })); }
        l.Add(Entry(a.Windows.Count > 0 ? "Open new window" : "Open", delegate { Launch(a); }));
        if (a.Pin == null) l.Add(Entry("Pin to dock", delegate { S.Pins.Add(LaunchTarget(a)); Repin(); }));
        else
        {
            int i = S.Pins.IndexOf(a.Pin);
            if (i > 0) l.Add(Entry("Move left", delegate { S.Pins.RemoveAt(i); S.Pins.Insert(i - 1, a.Pin); Repin(); }));
            if (i < S.Pins.Count - 1) l.Add(Entry("Move right", delegate { S.Pins.RemoveAt(i); S.Pins.Insert(i + 1, a.Pin); Repin(); }));
            l.Add(Entry("Unpin", delegate { S.Pins.Remove(a.Pin); Repin(); }));
        }
        if (a.Windows.Count > 0) l.Add(Entry(a.Windows.Count > 1 ? "Close all windows" : "Close window",
            delegate { foreach (var w in a.Windows) Native.PostMessage(w.H, 0x10, IntPtr.Zero, IntPtr.Zero); }));
        return l;
    }
    public void Repin() { Save(); signature = ""; Tick(); }

    List<MenuItem> SettingsEntries()
    {
        return new List<MenuItem> {
            Entry("Electron settings", OpenSettings),
            Entry("Task Manager", delegate { Native.Keys(0x11, 0x10, 0x1B); }),
            Entry("Quit and restore Windows taskbar", Quit) };
    }
    void OpenMenu(UIElement at, List<MenuItem> entries)
    {
        preview.Leave();
        Native.SetForegroundWindow(hwnd); // without focus the menu would not close on an outside click
        menu = new ContextMenu { PlacementTarget = at, Placement = S.Position == "Top" ? PlacementMode.Bottom : PlacementMode.Top };
        foreach (var e in entries) menu.Items.Add(e);
        menu.IsOpen = true;
    }

    // ---------- widgets (the rest is in Widgets.cs) ----------
    void Meter(Grid g, int row, string name, double f, out Border fill, out TextBlock val)
    {
        var l = Text(name, f, true, "TextBrush"); Grid.SetRow(l, row); g.Children.Add(l);
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
        track.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
        fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        track.Child = fill; Grid.SetRow(track, row); Grid.SetColumn(track, 1); g.Children.Add(track);
        val = Text("", f, true, "TextBrush"); val.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow(val, row); Grid.SetColumn(val, 2); g.Children.Add(val);
    }
    // Windows' own tray, for anything our App tray does not show: bring the real taskbar back for a moment.
    public void Peek()
    {
        if (!S.ReplaceTaskbar) return;
        peekUntil = DateTime.Now.AddSeconds(8);
        peeking = true; Place();
        Taskbar.Peek(); // the dock moves above it by itself, through the appbar notification
    }

    // ---------- every half second ----------
    static readonly string[] shell = { "Progman", "WorkerW", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "Shell_TrayWnd", "TopLevelWindowForOverflowXamlIsland", "ForegroundStaging", "MultitaskingViewFrame" };
    void Tick()
    {
        IntPtr fg = Native.GetForegroundWindow();
        string cls = Native.Class(fg);
        if (menu != null && menu.IsOpen && fg != hwnd && Native.GetForegroundWindow() != IntPtr.Zero && !menu.IsMouseOver) menu.IsOpen = false;
        if (fg != hwnd && fg != IntPtr.Zero && cls != "Shell_TrayWnd" && panel == null) lastActive = fg;

        int was = away; Look();
        if (away == 2) { if (was == 2 && IsVisible) Vanish(); return; } // no frames were drawn behind the game, so the way down never ended
        var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds;

        if (S.ReplaceTaskbar)
        {
            Native.POINT p; Native.GetCursorPos(out p);
            if (peekUntil > DateTime.Now) { if (p.Y > scr.Bottom - 350 && p.X > scr.Width / 2) peekUntil = DateTime.Now.AddSeconds(3); }
            else if (peeking) { peeking = false; Taskbar.Hide(); Place(); }
            else Taskbar.Show(false); // Windows brings it back on its own now and then
        }

        var wins = Native.Windows();
        wins.Sort((x, y) => x.H.ToInt64().CompareTo(y.H.ToInt64())); // z-order changes on every click; handles do not
        string sig = string.Join(",", wins.Select(w => w.H.ToString()));
        if (sig != signature)
        {
            var order = items; // keep already-open apps where they are
            signature = sig;
            var pins = S.Pins.Where(p => p.StartsWith("shell:") || p.StartsWith("steam:") || File.Exists(p)).Select(AppItem.FromPin).ToList();
            items = AppItem.Group(pins, wins)
                .OrderBy(a => a.Pin != null ? pins.IndexOf(a) : 1000 + Rank(order, a)).ToList();
            for (int i = 0; i < items.Count; i++) // the same app keeps its tile
            {
                var it = items[i]; var old = order.FirstOrDefault(o => o.Tile != null && o.Pin == it.Pin && o.Exe == it.Exe && o.Aumid == it.Aumid);
                if (old != null) { old.Windows = it.Windows; items[i] = old; }
            }
            double before = bar.ActualWidth;
            Room(true); Glide(BuildApps);
            Dispatcher.BeginInvoke((Action)delegate { if (bar.ActualWidth != before) Paint(); }, DispatcherPriority.Loaded);
        }
        foreach (var a in items)
        {
            bool active = a.Windows.Any(w => w.H == lastActive && !Native.IsIconic(w.H));
            a.Dot.Visibility = a.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            a.Dot.Width = active ? 14 : 4;
            ToolTipService.SetIsEnabled(a.Tile, a.Windows.Count == 0); // open apps show a preview instead
        }
        preview.Check();
        if (away == 0 && tick % 4 == 0) UpdateWidgets(); // nobody sees them while the bar is away
        if (away == 0 && tick % 2 == 0) PollMedia();
        if (++tick % 600 == 0 && (Forecast == null || Forecast.At < DateTime.Now.AddMinutes(-30))) LoadWeather();
    }
    static int Rank(List<AppItem> old, AppItem a)
    {
        int i = old.FindIndex(o => o.Matches(a.Exe, a.Aumid));
        return i < 0 ? 999 : i;
    }

    // ---------- our own Start, search, calendar... ----------
    GlassPanel panel; string panelKind;
    Button searchTile = new Button();
    public double Cpu;
    public void Toggle(string kind)
    {
        bool same = panel != null && panelKind == kind;
        if (panel != null) { var old = panel; panel = null; old.Close(); }
        preview.Leave();
        if (same) return;
        if (away == 1) Go(0);
        if (menu != null) menu.IsOpen = false;
        Button at; if (!anchors.TryGetValue(kind, out at)) at = kind == "search" ? searchTile : null;
        var p = kind == "calendar" ? new CalendarPanel(this, S) : kind == "quick" ? new QuickPanel(this, S) : kind == "system" ? new SystemPanel(this, S) : kind == "tray" ? new TrayPanel(this, S) : kind == "weather" ? new WeatherPanel(this, S) : kind == "ai" ? new AiPanel(this, S) : (GlassPanel)new StartMenu(this, S, kind == "search");
        panel = p; panelKind = kind;
        p.Closed += delegate { if (panel == p) panel = null; };
        p.OpenAt(kind == "start" || at == null || !at.IsVisible ? Left + Width / 2 : CentreOf(at));
    }
    public void WarmMenu() // builds the menu once, unseen, so the first real one opens at once
    {
        var m = new StartMenu(this, S, false); var c = (FrameworkElement)m.Content;
        c.Measure(new Size(m.Width, m.Height)); c.Arrange(new Rect(0, 0, m.Width, m.Height)); m.Close();
    }
    public void EnsureGroups() // starter groups, once
    {
        if (S.Groups != null || Apps.All.Count == 0) return;
        S.Groups = new List<AppGroup>();
        Action<string, Func<AppEntry, bool>> make = delegate(string name, Func<AppEntry, bool> pick)
        {
            var g = new AppGroup { Name = name };
            foreach (var a in Apps.All.Where(pick)) g.Apps.Add(new GroupApp { Id = a.Id, Name = a.Name });
            if (g.Apps.Count > 0) S.Groups.Add(g);
        };
        Func<string, string[]> names = s => s.Split('|');
        var fav = names("File Explorer|Microsoft Edge|Google Chrome|Firefox|Discord|Spotify|Settings|Microsoft Store|Photos|Calculator|Claude|WhatsApp");
        var launch = names("Steam|Epic Games Launcher|Ubisoft Connect|XBOX|EA|Battle.net|GOG GALAXY|Roblox Studio");
        var work = names("Word|Excel|PowerPoint|Outlook|OneNote|Microsoft Teams|Obsidian|Notepad|Visual Studio Code|Terminal|Paint|Snipping Tool");
        make("Favourites", a => fav.Contains(a.Name)); make("Games", a => a.Game || launch.Contains(a.Name)); make("Work", a => work.Contains(a.Name));
        Save();
    }

    // ---------- settings window ----------
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public void OpenSettings()
    {
        if (settingsWin != null) { settingsWin.Activate(); return; }
        var w = settingsWin = (Window)XamlReader.Parse(App.Res("Settings.xaml"));
        w.SourceInitialized += delegate { int on = 1; Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4); };
        w.Closed += delegate { settingsWin = null; };
        w.MaxHeight = SystemParameters.PrimaryScreenHeight - BarHeight * 2; // centred, so clear of the bar
        w.DataContext = S;

        var accents = (ListBox)w.FindName("AccentList");
        foreach (var c in new[] { "#34C759 Green", "#0A84FF Blue", "#BF5AF2 Purple", "#FF375F Pink", "#FF9F0A Orange", "#64D2FF Cyan", "#FFFFFF White" })
        {
            var it = new ListBoxItem { Tag = c.Substring(0, 7), Content = new Ellipse { Width = 20, Height = 20, Fill = B(c.Substring(0, 7)) }, ToolTip = c.Substring(8) };
            AutomationProperties.SetName(it, c.Substring(8));
            accents.Items.Add(it);
        }
        accents.SelectedValue = S.Accent;

        var auto = (CheckBox)w.FindName("Autostart");
        string cmd = "\"" + Assembly.GetExecutingAssembly().Location + "\"";
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) auto.IsChecked = k != null && (string)k.GetValue("Electron") == cmd;
        auto.Click += delegate
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (auto.IsChecked == true) k.SetValue("Electron", cmd); else k.DeleteValue("Electron", false);
        };

        var look = (FrameworkElement)w.FindName("Look"); var pool = (ContentControl)w.FindName("Pool");
        ((ListBox)w.FindName("Pages")).SelectionChanged += delegate(object o, SelectionChangedEventArgs e)
        {
            bool water = ((ListBox)o).SelectedIndex == 1;
            look.Visibility = water ? Visibility.Collapsed : Visibility.Visible;
            pool.Content = water ? new WidgetPage(this, S) : null; // built fresh, so it follows the current look
        };

        // Any change applies live after a short pause.
        Action changed = delegate { save.Stop(); save.Start(); };
        var root = (StackPanel)w.FindName("Root");
        var styles = (ListBox)w.FindName("StyleList");
        w.Loaded += delegate
        {
            root.AddHandler(RangeBase.ValueChangedEvent, (RoutedPropertyChangedEventHandler<double>)delegate { changed(); });
            root.AddHandler(ButtonBase.ClickEvent, (RoutedEventHandler)delegate { changed(); });
            root.AddHandler(Selector.SelectionChangedEvent, (SelectionChangedEventHandler)delegate(object o, SelectionChangedEventArgs e)
            {
                if (e.Source == styles)
                {
                    S.Style = (string)styles.SelectedValue;
                    S.Opacity = S.Style == "Glass" ? 45 : S.Style == "Midnight" ? 75 : S.Style == "Black" ? 100 : 85;
                    S.Notify();
                }
                changed();
            });
            var city = (TextBox)w.FindName("City");
            Action commit = delegate { city.GetBindingExpression(TextBox.TextProperty).UpdateSource(); changed(); };
            city.LostFocus += delegate { commit(); };
            city.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) commit(); };
        };
        ((Button)w.FindName("Quit")).Click += delegate { Quit(); };
        ((Button)w.FindName("Reset")).Click += delegate { S.ResetLook(); changed(); };
        w.Show();
        w.Topmost = true; w.Topmost = false; // comes to the front even when another app has focus
        w.Activate();
    }

    public void Leave()
    {
        if (!registered) return;
        var d = new Native.APPBARDATA { hWnd = hwnd };
        d.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(d);
        Native.SHAppBarMessage(1, ref d);
        registered = false;
    }
}

class Path2 // four rounded squares, the start mark
{
    public Brush Fill; public double Width, Height;
    public UIElement Shape()
    {
        var g = new UniformGrid { Rows = 2, Columns = 2, Width = Width, Height = Height };
        for (int i = 0; i < 4; i++) g.Children.Add(new Rectangle { Fill = Fill, RadiusX = 2, RadiusY = 2, Margin = new Thickness(1) });
        return g;
    }
}

public static class App
{
    public static string Res(string n)
    {
        using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n))) return r.ReadToEnd();
    }

    public static void Log(Exception e) { lock (Settings.Dir) File.AppendAllText(Path.Combine(Settings.Dir, "error.log"), DateTime.Now + "\n" + e + "\n\n"); }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--selftest") return SelfTest();
        if (args.Length == 2 && args[0] == "--watch") // helper process: undo everything if the dock dies
        {
            try { Process.GetProcessById(int.Parse(args[1])).WaitForExit(); } catch (ArgumentException) { }
            Taskbar.Restore();
            return 0;
        }
        bool first, dummy;
        using (new Mutex(true, "Electron.Single", out first))
        using (var open = new EventWaitHandle(false, EventResetMode.AutoReset, "Electron.OpenSettings", out dummy))
        {
            if (!first) { open.Set(); return 0; } // already running: just open its settings
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--watch " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata((int?)80));
            app.Resources = (ResourceDictionary)XamlReader.Parse(Res("Styles.xaml"));
            // The dock starts async work before Run() would set this up; without it, results land on the wrong thread.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { if (e.ExceptionObject is Exception) Log((Exception)e.ExceptionObject); };
            app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e)
            {
                Log(e.Exception); e.Handled = true; // one failed click must not take the taskbar down with it
            };
            var dock = new Dock(Settings.Load());
            app.Exit += delegate { dock.Leave(); Taskbar.Restore(); };
            var wait = ThreadPool.RegisterWaitForSingleObject(open, delegate { app.Dispatcher.BeginInvoke((Action)dock.OpenSettings); }, null, -1, false);
            dock.Show();
            Apps.Loaded += delegate { app.Dispatcher.BeginInvoke((Action)delegate { dock.EnsureGroups(); if (first) { first = false; dock.Repin(); dock.WidgetsChanged(); app.Dispatcher.BeginInvoke((Action)dock.WarmMenu, DispatcherPriority.ApplicationIdle); } }); };
            Apps.Refresh();
            Tray.Start();
            app.Dispatcher.BeginInvoke((Action)Fx.Warm, DispatcherPriority.ApplicationIdle);
            WinKey.Start(what => app.Dispatcher.BeginInvoke((Action)delegate { dock.Toggle(what); }));
            app.Run();
            wait.Unregister(null);
        }
        return 0;
    }

    static int SelfTest()
    {
        int fail = 0;
        Action<bool> ok = delegate(bool b) { fail = fail * 2 + (b ? 0 : 1); };
        var s = Settings.Parse("{\"IconSize\":9999,\"Accent\":\"junk\",\"Style\":\"White\"}");
        ok(s.IconSize == 56 && s.Accent == "#34C759" && s.Style == "White" && s.Radius == 18 && s.AutoHide);
        var pins = new[] { new AppItem { Pin = "a", Exe = @"C:\a.exe" }, new AppItem { Pin = "b", Aumid = "B!App" } };
        var g = AppItem.Group(pins, new[] {
            new Win { Exe = @"c:\A.EXE", Aumid = "" }, new Win { Exe = "x", Aumid = "b!app" },
            new Win { Exe = @"C:\c.exe", Aumid = "" }, new Win { Exe = @"C:\c.exe", Aumid = "" } });
        ok(g.Count == 3 && g[0].Windows.Count == 1 && g[1].Windows.Count == 1 && g[2].Windows.Count == 2);
        ok(XamlReader.Parse(Res("Styles.xaml")) is ResourceDictionary);
        ok(Apps.Score("Epic Games Launcher", "epic") == 3 && Apps.Score("Epic Games Launcher", "games") == 2 && Apps.Score("Discord", "cord") == 1 && Apps.Score("Word", "x") == 0);
        ok(Apps.Clean("a'; DROP%[x]") == "a ; DROP  x");
        s.Groups = new List<AppGroup> { new AppGroup { Name = "Mine", Apps = { new GroupApp { Id = "x", Name = "X" } } } }; s.Events["2026-01-02"] = new List<string> { "hi" };
        var back = Settings.Parse(new JavaScriptSerializer().Serialize(s));
        ok(back.Groups[0].Name == "Mine" && back.Groups[0].Apps[0].Name == "X" && back.Events["2026-01-02"][0] == "hi" && back.WinKey);
        var gl = Glass.Make(new byte[80 * 40 * 4], 80, 40, 12, 5); ok(gl.PixelWidth == 80);
        // settings from the version with one switch per widget
        ok(Settings.Parse("{\"ShowMedia\":false,\"ShowQuick\":false}").Widgets.SequenceEqual(new[] { "system", "weather", "clock", "ai" }) && Settings.Parse("{\"Magnify\":false}").HoverFx == "Off" && Settings.Parse(new JavaScriptSerializer().Serialize(new Settings())).Widgets.Contains("media") && Settings.Parse("{\"HoverFx\":\"Calm\",\"Widgets\":[\"clock\",\"clock\",null]}").Widgets.Count == 1);
        // tray messages: add, hide, version, remove
        var msg = new byte[964]; bool pic; var icons = new List<TrayIcon>();
        Action<int, uint> put = (o, v) => Buffer.BlockCopy(BitConverter.GetBytes(v), 0, msg, o, 4);
        put(0, 0x34753423); put(4, 0); put(12, 77); put(16, 5); put(20, 7); put(24, 0x401); put(28, 9); Buffer.BlockCopy(System.Text.Encoding.Unicode.GetBytes("Hello"), 0, msg, 32, 10);
        var ti = Tray.Read(msg, icons, out pic); ok(pic && icons.Count == 1 && ti.Tip == "Hello" && ti.Callback == 0x401);
        put(4, 1); put(20, 8); put(288, 1); put(292, 1); Tray.Read(msg, icons, out pic); ok(!pic && icons.Count == 1 && ti.Hidden);
        put(4, 4); put(808, 4); Tray.Read(msg, icons, out pic); ok(ti.Version == 4);
        put(4, 2); Tray.Read(msg, icons, out pic); ok(icons.Count == 0 && Tray.Read(new byte[40], icons, out pic) == null);
        // AI usage: one log line
        string aid; var use = AiUsage.Read("{\"message\":{\"model\":\"claude-opus-5-6\",\"id\":\"msg_1\",\"type\":\"message\",\"usage\":{\"input_tokens\":2,\"cache_creation_input_tokens\":30,\"cache_read_input_tokens\":400,\"output_tokens\":50}},\"type\":\"assistant\",\"timestamp\":\"2026-01-02T10:00:00.000Z\"}", out aid);
        ok(aid == "msg_1" && use.Fresh == 32 && use.Out == 50 && use.Cached == 400 && AiUsage.Name(use.Model) == "Opus 5.6" && AiUsage.Read("{\"type\":\"user\"}", out aid) == null);
        var lims = AiUsage.ParseLimits("{\"rate-limits\":{\"fiveHour\":{\"percentUsed\":56,\"resetsAt\":\"2026-01-02T10:00:00.000Z\"},\"week\":{\"percentUsed\":47.5,\"resetsAt\":\"2026-01-09T10:00:00.000Z\"}}}", new DateTime(2026, 1, 5));
        ok(lims[0].Used == 0 && lims[0].Reset == null && lims[1].Used == 47.5 && AiUsage.ParseLimits("{\"rate-limits\":{\"fiveHour\":null,\"week\":null}}", DateTime.Now) == null && AiUsage.ParseLimits("{}", DateTime.Now) == null);
        ok(AppVolume.Matches("Spotify.exe", "Spotify") && !AppVolume.Matches("Spotify.exe", "") && !AppVolume.Matches("Chrome", "Discord"));
        // a preview keeps the shape of its window
        ok(Preview.Fit(new Size(1920, 1080), new Rect(10, 10, 192, 200)) == new Rect(10, 56, 192, 108) && Preview.Fit(new Size(50, 50), new Rect(0, 0, 100, 100)) == new Rect(25, 25, 50, 50));
        // water: a push spreads, then everything comes to rest
        var rp = new Ripple(60, 300, 900, 13); rp.Hit(.5, .03, 400); for (int i = 0; i < 25; i++) rp.Step(.004); ok(Math.Abs(rp.At(.6)) > .01);
        bool moving = true; for (int i = 0; i < 2000; i++) moving = rp.Step(.004); ok(!moving && Math.Abs(rp.At(.5)) < .1);
        // forecast
        string wj = "{\"current_units\":{\"wind_speed_10m\":\"mp/h\"},\"current\":{\"time\":\"2026-01-02T10:15\",\"temperature_2m\":4.6,\"apparent_temperature\":1,\"relative_humidity_2m\":80,\"weather_code\":61,\"wind_speed_10m\":9,\"is_day\":1}," +
            "\"hourly\":{\"time\":[\"2026-01-02T09:00\",\"2026-01-02T10:00\",\"2026-01-02T11:00\"],\"temperature_2m\":[1,2,3],\"weather_code\":[0,1,2],\"precipitation_probability\":[0,null,50],\"is_day\":[1,1,1]}," +
            "\"daily\":{\"time\":[\"2026-01-02\"],\"weather_code\":[3],\"temperature_2m_max\":[6],\"temperature_2m_min\":[-1],\"precipitation_probability_max\":[70],\"sunrise\":[\"2026-01-02T08:20\"],\"sunset\":[\"2026-01-02T16:02\"]}}";
        var wx = Weather.Parse(wj, "X"); ok(wx.Hours.Count == 2 && wx.Hours[0].Temp == 2 && wx.WindUnit == "mph" && wx.Days[0].Min == -1 && wx.Sunset.Hour == 16);
        return fail;
    }
}
