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
[assembly: AssemblyTitle("Electron")]
[assembly: AssemblyProduct("Electron taskbar")]
[assembly: AssemblyVersion("1.9.0.0")]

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
    double iconSize, gap; // whole ones: in between, Windows rounds the tiles down and draws the bar across two pixels
    public double IconSize { get { return iconSize; } set { iconSize = Math.Round(value); } }
    public double Radius { get; set; }
    public double Gap { get { return gap; } set { gap = Math.Round(value); } }
    public bool Tiles { get; set; }
    public string HoverFx { get; set; } // Calm, Bouncy, Jelly, Glow, Neon, Off
    public string LaunchStyle { get; set; } // Water drop, Liquid metal, Portal, Black hole, Genie, Line, Grow, Zoom, Ripple, Off
    public string PanelFx { get; set; } // Liquid, Slide, Cascade, Fade, Spring, Side, Off
    [ScriptIgnore] public bool Metal { get { return Style == "Liquid metal"; } }
    public string SwitchStyle { get; set; } // for an app that is already open: Enlarge, Bubble, Slide, Doors, Blinds, Off
    [ScriptIgnore] public bool Magnify { get { return HoverFx != "Off"; } }
    [ScriptIgnore] public bool LaunchFx { get { return LaunchStyle != "Off"; } }
    public double Grow() { return HoverFx == "Bouncy" ? .7 : HoverFx == "Jelly" ? .46 : HoverFx == "Calm" || HoverFx == "Flip" ? .34 : HoverFx == "Neon" ? .12 : 0; }
    public bool Liquid { get; set; }
    public bool AiBars { get; set; } // plan usage on the Claude widget
    public bool ShowSearch { get; set; }
    public List<string> Widgets { get; set; } // ids, left to right; see Dock.Make
    public bool ReplaceTaskbar { get; set; }
    public string City { get; set; }
    public string Zone { get; set; } // the world clock's city
    public string Note { get; set; }
    public List<Todo> Todos { get; set; }
    public string Count { get; set; } // what the countdown counts to: a name from Dock.Feasts, or "2027-01-31|Exam"
    public int Drinks { get; set; } public int DrinkGoal { get; set; } public string DrinkDay { get; set; } // glasses of water on that day
    [ScriptIgnore] public bool Fresh; // nothing saved yet: the very first start
    public List<string> Pins { get; set; } // .lnk or .exe path, or shell:AppsFolder\<app id>

    public bool WinKey { get; set; }
    public bool AskedStart { get; set; } // whether to start with Windows; asked once
    public bool AutoUpdate { get; set; } // look for new versions and offer them
    public string Photo { get; set; } // the user's own picture on the bar, a file in Dir; "" for none
    public double PhotoAt { get; set; } // 0..100: which strip of it the bar shows
    public double[] Plain { get; set; } // tint and blur as they were without the photo
    public bool AutoHide { get; set; } // out of the way while an app is in use
    public double EdgeWait { get; set; } // seconds the mouse has to rest on the edge of the screen before the bar comes back

    public bool Bar { get; set; } // the three things Electron can do, each with its own switch
    public bool Cursor { get; set; }
    public bool Sounds { get; set; }
    public string CursorStyle { get; set; } // one of Pointer.Styles, or Windows
    public double CursorSize { get; set; } // percent
    public string CursorColour { get; set; } // "" for the style's own
    public bool CursorMoves { get; set; }
    public string Trail { get; set; } public string Click { get; set; } // one of Sparks.Trails and Sparks.Clicks, or Off
    public double TrailSize { get; set; } public double ClickSize { get; set; } // percent
    public string FxColour { get; set; } // of both; "" for their own
    public string Sound { get; set; } // one of Taps.Kinds
    public double SoundVolume { get; set; } public double SoundTone { get; set; } // percent; tone 50 is as it was made
    public bool SoundUp { get; set; } // letting go of the button sounds too

    public bool Live { get; set; } // a live wallpaper
    public string WallStyle { get; set; } // one of Wall.Kinds
    public Dictionary<string, WallLook> WallLooks { get; set; } // how each of them is set up
    [ScriptIgnore] public WallLook Paper { get { WallLook l; if (!WallLooks.TryGetValue(WallStyle, out l)) WallLooks[WallStyle] = l = new WallLook(); return l; } } // the one in use
    public string WallFps { get; set; } public string WallDetail { get; set; } // frames a second; Automatic, Sharp, Light

    public List<AppGroup> Groups { get; set; } // null until the first app scan fills it
    public Dictionary<string, List<string>> Events { get; set; } // yyyy-MM-dd to texts

    public event PropertyChangedEventHandler PropertyChanged;
    public static readonly bool Testing = Environment.GetEnvironmentVariable("ELECTRON_DATA") != null; // a trial copy with its own settings
    public static readonly string Dir = Home();
    // In the user's own data folder: always writable, and a newer download anywhere else finds the same settings.
    static string Home()
    {
        string to = Environment.GetEnvironmentVariable("ELECTRON_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Electron taskbar"), from = AppDomain.CurrentDomain.BaseDirectory;
        Directory.CreateDirectory(to); Bring(from, to);
        return to;
    }
    public static void Bring(string from, string to) // version 1.0 kept everything beside the program
    {
        string old = Path.Combine(from, "settings.json"), now = Path.Combine(to, "settings.json");
        if (File.Exists(now) || !File.Exists(old)) return;
        string pins = Path.Combine(from, "pins"), mark = Path.Combine(from, "taskbar.orig");
        Directory.CreateDirectory(Path.Combine(to, "pins"));
        if (Directory.Exists(pins)) foreach (var f in Directory.GetFiles(pins)) File.Copy(f, Path.Combine(to, "pins", Path.GetFileName(f)), true);
        if (File.Exists(mark)) File.Copy(mark, Path.Combine(to, "taskbar.orig"), true);
        var s = Parse(File.ReadAllText(old));
        if (s.Pins != null) s.Pins = s.Pins.Select(p => p.StartsWith(pins + "\\", StringComparison.OrdinalIgnoreCase) ? Path.Combine(to, "pins", Path.GetFileName(p)) : p).ToList();
        File.WriteAllText(now, new JavaScriptSerializer().Serialize(s)); // last, so a half-done move starts again
    }
    static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public Settings()
    {
        WallStyle = "Silk"; WallLooks = new Dictionary<string, WallLook>(); WallFps = "60"; WallDetail = "Automatic"; CursorStyle = "Glass"; CursorSize = 100; CursorColour = FxColour = ""; Trail = "Comet"; Click = "Ripple"; TrailSize = ClickSize = 100; Sound = "Thock"; SoundVolume = 60; SoundTone = 50; Bar = CursorMoves = SoundUp = true;
        ResetLook(); ShowSearch = ReplaceTaskbar = WinKey = AiBars = AutoHide = AutoUpdate = true; EdgeWait = 1; Widgets = new List<string> { "system", "media", "weather", "tray", "quick", "clock" }; City = Note = ""; Todos = new List<Todo>(); Zone = "New York"; Events = new Dictionary<string, List<string>>();
    }

    public void ResetLook()
    {
        Style = "Glass"; Accent = "#34C759"; Layout = "Floating"; Position = "Bottom";
        Opacity = 45; Blur = 24; IconSize = 30; Radius = 18; Gap = 6; Tiles = Liquid = true; HoverFx = "Calm"; LaunchStyle = "Water drop"; SwitchStyle = "Enlarge"; PanelFx = "Liquid"; Photo = ""; PhotoAt = 50; Plain = null;
        Notify();
    }
    public void Pick(string style) { Style = style; Opacity = style == "Glass" ? 45 : style == "Midnight" ? 75 : style == "Black" ? 100 : style == "White" ? 85 : 30; Notify(); }
    public void Notify() { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); }

    static double Clamp(double v, double lo, double hi) { return double.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v)); }
    static string Colour(string c) { try { return string.IsNullOrEmpty(c) ? "" : Pointer.Name((Color)ColorConverter.ConvertFromString(c)); } catch (FormatException) { return ""; } } // it also becomes part of a folder's name
    public static Settings Parse(string json)
    {
        var s = new JavaScriptSerializer().Deserialize<Settings>(json) ?? new Settings();
        s.Opacity = Clamp(s.Opacity, 0, 100); s.Blur = Clamp(s.Blur, 0, 60); s.IconSize = Clamp(s.IconSize, 18, 56);
        s.PhotoAt = Clamp(s.PhotoAt, 0, 100); s.Photo = Path.GetFileName(s.Photo ?? "");
        s.Radius = Clamp(s.Radius, 0, 36); s.Gap = Clamp(s.Gap, 0, 24); s.EdgeWait = Clamp(s.EdgeWait, 0, 3);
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
        if (s.PanelFx == "Rise" || s.PanelFx == null) s.PanelFx = "Liquid"; // what everyone had before there was water
        s.Widgets = (s.Widgets ?? new List<string>()).Where(w => !string.IsNullOrEmpty(w)).Distinct().ToList();
        if (s.City == null) s.City = "";
        s.Note = s.Note ?? ""; s.Todos = (s.Todos ?? new List<Todo>()).Where(t => t != null && !string.IsNullOrWhiteSpace(t.Text)).ToList(); s.Zone = s.Zone ?? "New York"; s.Count = s.Count ?? "New Year"; if (s.DrinkGoal < 1) s.DrinkGoal = 8;
        s.CursorSize = Clamp(s.CursorSize, 75, 225); s.TrailSize = Clamp(s.TrailSize, 40, 200); s.ClickSize = Clamp(s.ClickSize, 40, 200); s.SoundVolume = Clamp(s.SoundVolume, 0, 100); s.SoundTone = Clamp(s.SoundTone, 0, 100);
        if (!Pointer.Styles.Contains(s.CursorStyle)) s.CursorStyle = "Windows"; if (!Sparks.Trails.Contains(s.Trail)) s.Trail = "Off"; if (!Sparks.Clicks.Contains(s.Click)) s.Click = "Off"; if (!Taps.Kinds.Contains(s.Sound)) s.Sound = Taps.Kinds[0];
        s.WallStyle = Wall.Of(s.WallStyle).Name; if (s.WallFps != "30" && s.WallFps != "120") s.WallFps = "60"; if (s.WallDetail != "Sharp" && s.WallDetail != "Light") s.WallDetail = "Automatic";
        s.WallLooks = (s.WallLooks ?? new Dictionary<string, WallLook>()).Where(p => p.Value != null && Wall.Kinds.Any(k => k.Name == p.Key)).ToDictionary(p => p.Key, p => p.Value); foreach (var l in s.WallLooks.Values) l.Fix();
        s.CursorColour = Colour(s.CursorColour); s.FxColour = Colour(s.FxColour);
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
            catch
            {
                File.Copy(FilePath, FilePath + ".bad", true);
                try { s = Parse(File.ReadAllText(FilePath + ".bak")); } catch { } // damaged, by a power cut for example: the save before it
            }
        if (s == null) s = new Settings { Fresh = !File.Exists(FilePath) };
        if (s.Pins == null) s.Pins = ImportPins();
        return s;
    }
    public void Save()
    {
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak"); else File.Move(tmp, FilePath);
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
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    List<AppItem> items = new List<AppItem>();
    string signature; // null: build the row again, also when no window is open
    IntPtr hwnd, lastActive; public IntPtr LastActive { get { return lastActive; } }
    uint taskbarCreated, appbarMsg;
    bool registered, placing, peeking;
    DateTime peekUntil;
    ContextMenu menu;
    Window settingsWin;
    readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
    long pIdle, pTotal; int tick; readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

    public Dock(Settings s, Dock first = null, string on = null)
    {
        S = s; main = first; screen = on; All.Add(this); preview = new Preview(this, s);
        Title = "Electron"; WindowStyle = WindowStyle.None; Background = Brushes.Transparent; // see-through by way of Native.SeeThrough
        ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false; UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 12;
        var row = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(widgets, System.Windows.Controls.Dock.Right);
        row.Children.Add(apps); row.Children.Add(widgets);
        bar.Children.Add(liquid); bar.Children.Add(tint); tint.Child = row;
        // Shrinks everything instead of running off screen when many apps are open.
        Content = fit = new Viewbox { Child = bar, StretchDirection = StretchDirection.DownOnly, RenderTransform = new TransformGroup { Children = { squeeze, shift } } };
        ContentRendered += delegate { if (!down && !gone) Slide(false, null); };
        linger.Tick += delegate { if (Busy()) idle = 0; else if (++idle > 2) { idle = 0; linger.Stop(); Look(); } };
        fresh.Tick += delegate { fresh.Stop(); if (away == 0 && IsVisible) Paint(); };
        dwell.Tick += delegate { if (!Tucked || !OnEdge()) { dwell.Stop(); if (Tucked) Wall.Unfollow(this); } else if (DateTime.Now >= touched.AddSeconds(S.EdgeWait)) { dwell.Stop(); Reveal(); } };
        apps.MouseMove += delegate(object o, MouseEventArgs e) { Wave(e.GetPosition(apps).X); };
        apps.MouseLeave += delegate { Wave(-9999); };
        bar.MouseMove += delegate(object o, MouseEventArgs e) // the outline makes room for the icons, and swells a little for widgets
        { if (S.Liquid && carried == null && !Sliding) liquid.Aim(e.GetPosition(bar).X, S.IconSize * 1.15, apps.IsMouseOver && !searchTile.IsMouseOver ? S.IconSize * S.Grow() * 1.4 + 5 : 5); };
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        settle.Tick += delegate { settle.Stop(); if (!bar.IsMouseOver && slide.X == slide.To && carried == null && moves.Count == 0) Room(false); };
        preview.Changed += delegate { settle.Stop(); if (preview.Out) Room(true); else settle.Start(); }; // the water stands up to it
        bar.MouseEnter += delegate { settle.Stop(); Room(true); };
        bar.MouseLeave += delegate { liquid.Aim(0, 1, 0); settle.Stop(); settle.Start(); };
        bar.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (S.Liquid) liquid.Splash(e.GetPosition(bar).X, S.HoverFx == "Bouncy" ? -330 : -170); };
        bar.MouseLeftButtonDown += delegate { Dismiss(); }; // beside the buttons
        bar.MouseRightButtonUp += delegate { OpenMenu(bar, SettingsEntries()); };
        bar.SizeChanged += delegate { if (hwnd != IntPtr.Zero && stripBottom > 0) Room(bar.IsMouseOver || slide.X != slide.To || moves.Count > 0); };
        CarrySetup(); if (main == null) UpdateSetup();
        SourceInitialized += OnReady; Closed += delegate { Ended(); };
        Closing += delegate(object o, System.ComponentModel.CancelEventArgs e) { e.Cancel = !gone; }; // other programs and Alt+F4 cannot close the bar; when Electron itself ends this is not asked
        settled.Tick += delegate { settled.Stop(); if (main == null && Replaces && !peeking) Taskbar.Hide(); signature = null; Apps.Refresh(); };
        warm.Tick += delegate { WarmMenu(); };
        retry.Tick += delegate { Save(); }; noted.Tick += delegate { noted.Stop(); Note("Changes save by themselves"); };
        save.Tick += delegate { save.Stop(); Everywhere(); Save(); }; tune.Tick += delegate { tune.Stop(); Tune(); Save(); };
        if (main != null) return;
        Wall.Turned = delegate { Dispatcher.BeginInvoke((Action)delegate { foreach (var d in All.ToList()) d.Paint(); }); };
        SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke((Action)Everywhere); Wall.Changed(); }; SystemEvents.SessionSwitch += delegate(object o, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionLock) Wall.Locked(true); else if (e.Reason == SessionSwitchReason.SessionUnlock) Wall.Locked(false); };
        SystemEvents.UserPreferenceChanged += delegate(object o, UserPreferenceChangedEventArgs e)
        { if (e.Category == UserPreferenceCategory.Desktop) Dispatcher.BeginInvoke((Action)delegate { foreach (var d in All) d.Paint(); }); };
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
        heard = delegate(IntPtr k, uint ev, IntPtr h, int obj, int child, uint th, uint tm) { if (main == null) { Feel.Calm(Game()); Wall.See(); } Look(); if (away != 0) return; looks = 3; fresh.Stop(); fresh.Start(); if (!Native.Mine(Native.GetForegroundWindow())) Front(); Tick(); };
        hook1 = Native.SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2); // another app came to the front
        hook2 = Native.SetWinEventHook(0x16, 0x17, IntPtr.Zero, heard, 0, 0, 2); // minimised or back again
        beat.Tick += delegate { Tick(); };
        beat.Start();
        Tick();
        if (main != null) return;
        Save(); Dispatcher.BeginInvoke((Action)Spread, DispatcherPriority.Background); // the main screen first
    }

    IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == taskbarCreated && Taskbar.Real() != realBar) { realBar = Taskbar.Real(); registered = false; Dispatcher.BeginInvoke((Action)Apply); settled.Stop(); settled.Start(); if (main == null) Wall.Changed(); } // Explorer has (re)started
        else if (m == 0x200 && Tucked) Dispatcher.BeginInvoke((Action)Touch);
        else if (m == 0x21) { handled = true; return (IntPtr)3; } // a press must not take the focus from an open panel: it would close, and the release would open it again
        else if (m == 0x84 && preview.Out) // the empty space above the bar lets the mouse through to the preview behind it
        {
            Native.RECT r; Native.GetWindowRect(h, out r); int y = (short)(l.ToInt32() >> 16) - r.T;
            if (y < stripTop || y >= stripBottom) { handled = true; return (IntPtr)(-1); }
        }
        else if (m == appbarMsg && w.ToInt32() == 1 && !placing) Dispatcher.BeginInvoke((Action)Place);
        return IntPtr.Zero;
    }

    // We may be up before Explorer, which takes a while to listen properly and to know every app and icon.
    readonly DispatcherTimer settled = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
    IntPtr realBar = Taskbar.Real(); // our tray sends the same message without Explorer having restarted

    public void Save()
    {
        if (main != null) { main.Save(); return; }
        retry.Stop();
        try { S.Save(); Note("Saved"); }
        catch (Exception ex) { App.Log(ex); Note("Could not save, trying again"); retry.Start(); } // a virus scanner or backup has the file open
    }
    readonly DispatcherTimer retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }, noted = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    void Note(string text) // in the settings window
    {
        if (settingsWin == null) return;
        ((TextBlock)settingsWin.FindName("Saved")).Text = text; noted.Stop(); if (text == "Saved") noted.Start();
    }
    public void Flush() { if (save.IsEnabled || retry.IsEnabled) { save.Stop(); Save(); } } // the last change, when we quit right after it

    // ---------- look ----------
    public static SolidColorBrush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

    public static Brush Steel(double bright) // a picture of liquid metal, for where the graphics card does not draw it
    {
        var g = new GradientStopCollection(); double at = 0; foreach (int v in new[] { 60, 150, 240, 84, 32, 122, 58 }) { byte b = (byte)(v * bright); g.Add(new GradientStop(Color.FromRgb(b, b, (byte)Math.Min(255, b * 1.04)), at / 6)); at++; }
        return Goo.Ice(new LinearGradientBrush(g, 62));
    }
    static Brush Sample(string style) { return style == "Liquid metal" ? Steel(.7) : B(style == "White" ? "#D9FFFFFF" : style == "Midnight" ? "#D90A1030" : style == "Black" ? "#FF000000" : "#80303038"); }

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
        Func<string, string, Brush> down = (a, b) => Goo.Ice(new LinearGradientBrush(B(a).Color, B(b).Color, 90)); // light falls on them from above
        r["CardBrush"] = light ? down("#80FFFFFF", "#4DFFFFFF") : down("#1FFFFFFF", "#0AFFFFFF");
        r["CardStroke"] = light ? down("#CCFFFFFF", "#1F000000") : down("#52FFFFFF", "#12FFFFFF");
        r["HoverBrush"] = B(light ? "#1F000000" : "#2BFFFFFF");
        r["TileRadius"] = new CornerRadius(Math.Max(0, S.Radius - 6));
        r["TileHover"] = B(S.Liquid && !S.Tiles ? "#00FFFFFF" : "#FFFFFFFF"); // the liquid edge already shows what is under the mouse
        Pop.Kind = S.HoverFx; liquid.Loose = Pop.Loose;
        liquid.Radius = S.Radius; liquid.Light = light; liquid.Metal = S.Metal && Photo.File(S) == null; liquid.Pad = Math.Max(48, S.IconSize * 1.6); liquid.Down = S.Position == "Top";
        tint.Padding = new Thickness(3, 6, 3, 6);
        bar.Height = tile + 14;
        liquid.Edge = light ? (Brush)B("#CCFFFFFF") : Goo.Ice(new LinearGradientBrush(Color.FromArgb(0x80, 255, 255, 255), Color.FromArgb(0x1F, 255, 255, 255), 90));
        Color c = (Color)ColorConverter.ConvertFromString(light ? "#FFFFFF" : S.Style == "Midnight" ? "#0A1030" : S.Style == "Black" ? "#000000" : S.Metal ? "#0F1014" : "#101014");
        c.A = (byte)(S.Style == "Black" && Photo.File(S) == null ? 178 + S.Opacity * .77 : S.Opacity * 2.55);
        r["TintBrush"] = liquid.Tint = Goo.Ice(new SolidColorBrush(c)); liquid.Lay();
        WinKey.Enabled = S.WinKey && S.Bar; if (main == null) Tune();

        peeking = false; peekUntil = DateTime.MinValue; greet = DateTime.Now.AddSeconds(S.Fresh ? 9 : 3);
        if (main == null) { if (Replaces) Taskbar.Hide(); else Taskbar.Restore(); }
        made.Clear(); BuildWidgets();
        foreach (var a in items) a.Tile = null; // sizes may have changed: make every tile again
        startTile = null; signature = null; Outdated();
        Place();
        Tick();
    }

    void Place()
    {
        if (gone) return;
        placing = true;
        double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; // shortcut: Windows enlarges the bar itself on a screen with another scale, a little soft; per-monitor awareness when that bothers someone
        Measure(dpi);
        int thick = (int)Math.Ceiling((bar.Height + S.Gap * 2) * dpi);
        var d = new Native.APPBARDATA { hWnd = hwnd, msg = appbarMsg, edge = S.Position == "Top" ? 1u : 3u };
        d.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(d);
        bool reserve = S.Bar && (!S.AutoHide || peeking); // a bar that hides takes no space from other windows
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
    readonly Spring slide = new Spring(1); bool down, landed; Action after; // slide: 1 is past the edge of the screen, 0 in place
    readonly TranslateTransform shift = new TranslateTransform(); readonly ScaleTransform squeeze = new ScaleTransform();
    int ready; // frames to wait for that picture, so making it does not show as a hitch
    bool Sliding { get { return slide.X != slide.To; } }
    void Slide(bool away, Action then)
    {
        if (tint.CacheMode == null) { ready = 2; tint.CacheMode = Goo.Ice(new BitmapCache(PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11)); } // what is on the glass moves as one picture, which stays ready while the bar is away
        if (away) { liquid.Aim(0, 1, 0); Wave(-9999); preview.Sink(); }
        down = away; landed = false; after = then; slide.To = away ? 1 : 0; Room(true); Loop.Run(Slip);
    }
    void Put()
    {
        bool top = S.Position == "Top"; fit.RenderTransformOrigin = new Point(.5, top ? 0 : 1);
        shift.Y = (top ? -1 : 1) * slide.X * (BarHeight - S.Gap + 2); squeeze.ScaleX = squeeze.ScaleY = 1 - .14 * Goo.Clamp(slide.X); Settle();
    }
    bool Slip(double dt)
    {
        if (gone) return false;
        if (ready > 0) { ready--; shift.Y += .001; return true; } // WPF naps for 16 ms after a frame in which nothing changed
        bool busy = false;
        if (!SystemParameters.ClientAreaAnimation) { slide.X = slide.To; slide.V = 0; }
        else for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = slide.Step(dt / n, down ? 420 : 260, down ? 40 : Pop.Loose ? 17 : 32);
        if (down && slide.X > .98) { busy = false; slide.X = 1; slide.V = 0; }
        Put();
        if (!down && !landed && slide.X < .02) { landed = true; if (S.Liquid) liquid.Slosh(130); }
        if (busy) return true;
        if (!down) { tint.CacheMode = null; Room(bar.IsMouseOver); if (apps.IsMouseOver) Wave(Mouse.GetPosition(apps).X); }
        if (after != null) { var a = after; after = null; a(); }
        return false;
    }
    void Vanish() { Hide(); Fx.Rest(); preview.Rest(); Tidy(); }
    internal static void Tidy() { GC.Collect(2, GCCollectionMode.Forced, false); } // in the background: stopping everything would hold up the keyboard hook, and with it all input

    // ---------- out of the way ----------
    int away, idle; // 0: here, 1: tucked behind the edge of the screen until the mouse touches it, 2: gone, for full-screen games and videos
    bool Tucked { get { return away == 1 && slide.X == 1; } }
    DateTime greet; Native.WinEvent heard; // the delegate must stay referenced while hooked
    readonly DispatcherTimer linger = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; // only runs while the bar is up over an app
    void Look() // where should the bar be now?
    {
        if (gone) return;
        IntPtr fg = Native.GetForegroundWindow(); int want = Wish(fg, Native.Class(fg));
        if (want == 1 && away == 0 && (linger.IsEnabled || Busy())) { linger.Start(); return; }
        idle = 0; linger.Stop(); if (want != away) Go(want);
    }
    bool Replaces { get { return S.Bar && S.ReplaceTaskbar; } }
    static bool Game() { IntPtr fg = Native.GetForegroundWindow(); return Array.IndexOf(shell, Native.Class(fg)) < 0 && All.Any(d => d.Fills(fg)); } // something fills a whole screen
    int Wish(IntPtr fg, string cls)
    {
        if (!S.Bar) return 2; // switched off
        bool system = Array.IndexOf(shell, cls) >= 0, desk = cls == "Progman" || cls == "WorkerW";
        if (All.Count > 1 && fg != hwnd && (desk || !Here(fg))) // in use is another screen, or the desktop: what lies in front on this one counts
        {
            var top = Native.Windows().FirstOrDefault(w => !Native.IsIconic(w.H) && Here(w.H));
            return top != null && Fills(top.H) ? 2 : top == null || desk || !S.AutoHide ? 0 : 1;
        }
        // A maximised window covers the whole screen too, now that no space is kept free; games are not maximised but simply that large.
        if (!system && Fills(fg)) return 2;
        if (!S.AutoHide || desk || fg != hwnd && Native.Mine(fg)) return 0;
        if (!system && fg != hwnd && fg != IntPtr.Zero && !Native.IsIconic(fg)) return 1;
        return Native.Windows().Any(w => !Native.IsIconic(w.H) && Here(w.H)) ? 1 : 0; // Alt+Tab and the like: stay as we are
    }
    bool Busy() // something on it is still in use
    {
        if (panel != null || carried != null || peeking || preview.Out || menu != null && menu.IsOpen || DateTime.Now < greet) return true;
        if (OnEdge()) return true;
        Native.POINT p; Native.RECT r; Native.GetCursorPos(out p); Native.GetWindowRect(hwnd, out r);
        double k = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11, half = (Math.Min(Width, bar.ActualWidth) / 2 + 24) * k;
        return p.Y >= r.T + stripTop && p.Y < r.T + stripBottom && Math.Abs(p.X - (r.L + r.R) / 2.0) < half;
    }
    bool OnEdge() // is the mouse on the very last line of the screen?
    {
        Native.POINT p; Native.RECT r; Native.GetCursorPos(out p); Native.GetWindowRect(hwnd, out r);
        return p.X >= r.L && p.X < r.R && p.Y == r.T + (S.Position == "Top" ? stripTop : stripBottom - 1);
    }
    readonly DispatcherTimer dwell = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; DateTime touched; // only runs while the mouse rests on the edge
    void Touch()
    {
        if (!Tucked || dwell.IsEnabled) return;
        if (S.EdgeWait == 0) Reveal(); else { touched = DateTime.Now; dwell.Start(); Paint(); } // so the glass is ready by then
    }
    void Go(int to)
    {
        away = to; beat.Interval = TimeSpan.FromMilliseconds(to == 0 ? 500 : 1000);
        if (to == 0) { if (kept == null || Fx.Cold || !preview.IsVisible) warm.Start(); if (!IsVisible) Show(); Front(); UpdateWidgets(); Paint(); Slide(false, null); return; }
        HideNotice();
        if (to == 2) { if (panel != null) panel.Close(); Slide(true, delegate { Wall.Unfollow(this); Vanish(); }); return; } // no drawing, no polling, memory handed back, one cheap look per second
        if (!IsVisible) Show();
        Slide(true, delegate { Wall.Unfollow(this); Room(false); Tidy(); });
    }
    void Reveal()
    {
        if (!Tucked) return;
        Go(0); linger.Start(); // goes away again once the mouse has left
    }
    public void Uninstall() { if (main != null) { main.Uninstall(); return; } if (!Setup.Confirm()) return; try { Setup.Leave(); } catch (Exception e) { App.Log(e); MessageBox.Show("Could not uninstall.\n" + e.Message, "Electron"); return; } Quit(); }
    public void Hello() // the first time after installing
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        t.Tick += delegate
        {
            t.Stop(); if (notice != null || away == 2) return; notice = new Notice(this, S);
            notice.Say("Electron is installed", "This is your new taskbar. " + (S.AutoHide ? "It slides away while you use an app: rest the mouse on the very bottom of the screen for a second to bring it back. " : "") + "Press the Windows key for your apps, or right-click the bar for settings.", new KeyValuePair<string, Action>("Got it", HideNotice));
            notice.Show();
        };
        t.Start();
    }
    void Quit()
    {
        if (main != null) { main.Quit(); return; }
        var late = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; late.Tick += delegate { Application.Current.Shutdown(); }; late.Start(); // Windows may not be drawing us, and then the way down never ends
        foreach (var d in All) { d.beat.Stop(); if (d != this && d.IsVisible) d.Slide(true, null); }
        if (IsVisible) Slide(true, Application.Current.Shutdown); else Application.Current.Shutdown();
    }

    int stripTop, stripBottom;
    Int32Rect room = new Int32Rect(-1, 0, 0, 0);
    // The window is as wide as the screen, but only the bar itself may take the mouse: everything beside it belongs to the app behind.
    // The space above the bar only exists while icons may jump into it.
    void Room(bool on)
    {
        var shownOn = PresentationSource.FromVisual(this); if (gone || shownOn == null) return; // not on the screen yet
        on |= preview.Out; double dpi = shownOn.CompositionTarget.TransformToDevice.M11;
        bool top = S.Position == "Top"; int full = (int)Math.Ceiling(Width * dpi), all = (int)Math.Ceiling(Height * dpi), a = on ? top ? stripTop : 0 : stripTop, b = on && top ? all : stripBottom;
        double half = Math.Min(Width, Math.Max(bar.ActualWidth, liquid.Wide)) / 2 + (on ? 44 : 9); // on: icons and water swell sideways too
        int l = Math.Max(0, (int)((Width / 2 - half) * dpi)), r = Math.Min(full, (int)Math.Ceiling((Width / 2 + half) * dpi));
        if (Tucked) { l = 0; r = full; if (top) b = a + 1; else a = b - 1; } // one line of pixels at the very edge, which feels for the mouse
        var now = new Int32Rect(l, a, Math.Max(1, r - l), b - a);
        if (now != room) { room = now; Native.Only(hwnd, l, a, l + now.Width, b); }
    }
    public void Front() { Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    // ---------- what the glass shows ----------
    // A picture of what is really behind the bar, taken before it comes up and again when another window comes to the front.
    // shortcut: a video behind the bar stands still in the glass, and a screen recording can miss the bar for a frame while the picture is taken; a live picture would cost a game its frames.
    bool taking, again; int looks; readonly DispatcherTimer fresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
    public async void Paint()
    {
        if (gone || hwnd == IntPtr.Zero || bar.ActualWidth < 1) return;
        if (!Pane.Works) { PaintPlain(); return; }
        if (taking) { again = true; return; }
        taking = true;
        double k = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11, pad = liquid.Pad; string photo = Photo.File(S);
        var at = bar.TranslatePoint(new Point(0, 0), fit) + VisualTreeHelper.GetOffset(fit); // where it rests, also while it is still coming up
        var r = new Rect((Left + at.X - pad) * k, (Top + at.Y - pad) * k, (bar.ActualWidth + 2 * pad) * k, (bar.ActualHeight + 2 * pad) * k); if (photo == null) r.Intersect(new Rect(scr.X, scr.Y, scr.Width, scr.Height));
        if (!r.IsEmpty && r.Width >= 8 && r.Height >= 8)
        {
            int x = (int)r.X, y = (int)r.Y, w = (int)r.Width, h = (int)r.Height; double blur = S.Blur * k, part = S.PhotoAt / 100; bool white = S.Style == "White"; string want = photo == null ? null : photo + "|" + w + "|" + h + "|" + blur + "|" + part + "|" + white; bool moving = photo == null && Behind(r, k, pad, blur, white), seen = photo == null && IsVisible && !Tucked && !moving; if (moving) want = worn; else Wall.Unfollow(this);
            if (seen) Unseen(true);
            try
            {
                if (!moving && (want == null || want != worn)) // a photo stays the same until something about it changes
                {
                    var b = await System.Threading.Tasks.Task.Run(() => photo == null ? Backdrop.Screen(x, y, w, h, (int)blur) : new Backdrop(Photo.Strip(photo, w, h, part, (int)(pad * k), white), (int)blur));
                    if (gone) return;
                    bool other = b.Sum != sum; sum = b.Sum; if (photo != null || !other) looks = 0; else if (looks > 0) { looks--; fresh.Stop(); fresh.Start(); } // still changing: look again
                    liquid.Own = photo != null; liquid.Murk = photo == null ? .5 : 0; liquid.Back = photo == null ? new Rect(x / k - Left, y / k - Top, w / k, h / k) : new Rect(-pad, -pad, w / k, h / k);
                    liquid.Draw(); if (liquid.Glass != null) liquid.Glass.Behind(b.Sharp, b.Soft);
                    light = photo == null ? b.Dim(white) : 1; worn = want;
                }
            }
            catch (System.ComponentModel.Win32Exception) { } // no picture while the PC is locked; the glass keeps what it had
            catch (Exception e) { App.Log(e); }
            finally { if (seen) Unseen(false); }
        }
        liquid.Draw(); Settle(); liquid.Dress(k, light);
        taking = false; if (again) { again = false; Paint(); }
    }
    bool Behind(Rect r, double k, double pad, double blur, bool white) // only a live wallpaper lies behind the bar: its glass gets a small moving picture of it, instead of one photo
    {
        var core = Rect.Inflate(r, -pad * k * .6, -pad * k * .6); if (!Wall.On || !IsVisible || Tucked && !dwell.IsEnabled || Native.Windows().Any(w => { Native.RECT q; return !Native.IsIconic(w.H) && Native.GetWindowRect(w.H, out q) && core.IntersectsWith(new Rect(q.L, q.T, Math.Max(0, q.R - q.L), Math.Max(0, q.B - q.T))); })) return false;
        int per = blur >= 8 ? 4 : 2; bool first = true; var back = new Rect(r.X / k - Left, r.Y / k - Top, r.Width / k, r.Height / k);
        return Wall.Follow(this, screen, scr, new System.Drawing.Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height), per, delegate(byte[] px, int w, int h)
        {
            var b = new Backdrop(px, w, h, (int)(blur / per)); Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate
            {
                if (gone || liquid.Glass == null) return; double was = light; light = b.Dim(white); worn = null; sum = 0; liquid.Glass.Behind(b.Sharp, b.Soft);
                if (first || Math.Abs(light - was) > .004) { first = false; liquid.Own = false; liquid.Murk = .5; liquid.Back = back; liquid.Draw(); Settle(); liquid.Dress(k, light); }
            });
        });
    }
    long sum; double light = 1; string worn; // the photo it shows, and how
    void Settle() // tells the glass where it is now
    {
        Point a = liquid.TranslatePoint(new Point(0, 0), this), b = liquid.TranslatePoint(new Point(100, 100), this);
        liquid.Settle(new Matrix((b.X - a.X) / 100, 0, 0, (b.Y - a.Y) / 100, a.X, a.Y));
    }
    public async System.Threading.Tasks.Task Wear(string file) // the user's own photo on every bar
    {
        double w = bar.ActualWidth, h = bar.ActualHeight; string name = null; double best = .5;
        await System.Threading.Tasks.Task.Run(() => { name = Photo.Keep(file); best = Photo.Best(Path.Combine(Settings.Dir, name), w, h); });
        if (S.Photo == "") S.Plain = new[] { S.Opacity, S.Blur }; // a photo is meant to be seen: clear at first, the sliders still work
        S.Photo = name; S.PhotoAt = Math.Round(best * 100); S.Opacity = S.Blur = 0; S.Notify(); Everywhere(); Save(); Photo.Forget(name);
    }
    public void Bare()
    {
        S.Photo = ""; if (S.Plain != null && S.Plain.Length == 2) { S.Opacity = S.Plain[0]; S.Blur = S.Plain[1]; } S.Plain = null; S.Notify(); Everywhere(); Save(); Photo.Forget("");
    }
    void PaintPlain() // without a graphics card: a blurred crop of the wallpaper, made once
    {
        string path = All.Count > 1 ? Native.Wallpaper(scr) : Native.Wallpaper(), photo = Photo.File(S); worn = null;
        if (photo == null && (S.Style == "Black" || S.Metal) || bar.ActualWidth < 1) { liquid.Fill = S.Metal ? Steel(.5) : null; liquid.Draw(); return; }
        try
        {
            int bw = (int)bar.ActualWidth, bh = (int)bar.ActualHeight;
            if (photo != null)
            {
                var own = new byte[bw * bh * 4]; new Backdrop(Photo.Strip(photo, bw, bh, S.PhotoAt / 100, 0, S.Style == "White"), (int)S.Blur).Sharp.CopyPixels(own, bw * 4, 0);
                Pour(Glass.Make(own, bw, bh, S.Radius, 0, !S.Liquid)); return;
            }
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
            double sw = Area.Width, sh = Area.Height;
            double k = Math.Max(sw / img.Width, sh / img.Height), w = img.Width * k, h = img.Height * k;
            var at = bar.TranslatePoint(new Point(0, 0), fit) + VisualTreeHelper.GetOffset(fit); // where it rests, also while it is still coming up
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
                dc.DrawImage(img, new Rect((sw - w) / 2 - at.X, (sh - h) / 2 - at.Y - (Top - Area.Y), w, h));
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
        if (!S.Magnify || Sliding) return;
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
        var b = new Open { Content = content, Height = h, MinWidth = h, ToolTip = name, Style = (Style)Application.Current.Resources["Tile"] };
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
        return i == null ? null : icons[key] = i; // not there yet: look again later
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
            var g = new OpenGrid { Width = S.IconSize + 12, Height = S.IconSize + 12 };
            var im = new Image { Source = IconFor(a), Width = S.IconSize, Height = S.IconSize, Margin = new Thickness(0, 0, 0, 2) };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.Linear);
            g.Children.Add(im);
            a.Dot = new Border { Height = 3, Width = 4, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
            a.Dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            g.Children.Add(a.Dot);
            a.Tile = Tile(g, NameOf(a), delegate { Activate(a); });
            a.Icon = im; a.Pop = AddPop(a.Tile, g, im);
            a.Tile.MouseEnter += delegate { if (menu == null || !menu.IsOpen) preview.Point(a); };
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

    public static string NameOf(AppItem a)
    {
        if (a.Pin != null && (!a.Pin.StartsWith("shell:") || Apps.Find(a.Pin, "") != null)) return a.Name;
        try { if (a.Exe != "" && a.Exe.IndexOf("ApplicationFrameHost") < 0) { var d = FileVersionInfo.GetVersionInfo(a.Exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d; } }
        catch (IOException) { }
        return a.Windows.Count > 0 ? a.Windows[0].Title : a.Aumid.Split('_')[0];
    }

    void Activate(AppItem a)
    {
        Dismiss();
        if (a.Windows.Count == 0) { Launch(a); return; }
        if (a.Windows.Count > 1)
        {
            preview.Ask(a); // pick one
            return;
        }
        if (S.Magnify) a.Pop.Kick(420);
        if (a.Windows[0].H == lastActive && !Native.IsIconic(lastActive)) { preview.Leave(); Native.Minimise(lastActive); }
        else Fx.Bring(a.Windows[0].H, S.SwitchStyle, preview, a.Icon);
    }
    readonly Preview preview;
    public double CentreOf(FrameworkElement at) { return at.TranslatePoint(new Point(at.ActualWidth / 2, 0), fit).X + VisualTreeHelper.GetOffset(fit).X + Left; } // where it rests, also while the bar moves
    public static void Focus(IntPtr h) { if (Native.IsIconic(h)) Native.Restore(h); Native.SetForegroundWindow(h); }

    static string LaunchTarget(AppItem a) { return a.Pin ?? (a.Aumid.Contains("!") ? @"shell:AppsFolder\" + a.Aumid : a.Exe); }
    void Launch(AppItem a)
    {
        preview.Leave();
        if (S.LaunchFx) Fx.Launch(a.Icon, S.LaunchStyle);
        if (S.Liquid) liquid.Splash(a.Icon.TranslatePoint(new Point(a.Icon.ActualWidth / 2, 0), bar).X, 520);
        if (S.Magnify) // keeps hopping until the window is there; the dock then rebuilds this tile
        {
            int had = a.Windows.Count; var until = DateTime.Now.AddSeconds(8);
            a.Pop.Hop(() => DateTime.Now < until && a.Windows.Count == had && items.Contains(a));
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
        foreach (var x in a.Windows) { var w = x; l.Add(Entry(w.Title, delegate { Fx.Bring(w.H, S.SwitchStyle, preview, a.Icon); })); }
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
            delegate { foreach (var w in a.Windows) Native.Shut(w.H); }));
        return l;
    }
    public void Repin() { Save(); foreach (var d in All.ToList()) { d.signature = null; d.Tick(); } }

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
    static void Ease(FrameworkElement e, double w, double least = 1.5) // glides to its new width; changes nobody would see glide just happen
    {
        if ((double)e.GetAnimationBaseValue(WidthProperty) == w) return;
        double from = e.ActualWidth; e.Width = w; if (!e.IsVisible || Math.Abs(w - from) < least || !SystemParameters.ClientAreaAnimation) return;
        var go = new DoubleAnimation(from, w, TimeSpan.FromSeconds(.3)) { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase() }; Timeline.SetDesiredFrameRate(go, 90); e.BeginAnimation(WidthProperty, go);
    }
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
        if (main != null) { main.Peek(); return; }
        if (!Replaces) return;
        peekUntil = DateTime.Now.AddSeconds(8);
        foreach (var d in All) { d.peeking = true; d.Place(); }
        Taskbar.Peek(); // the dock moves above it by itself, through the appbar notification
    }

    // ---------- every half second ----------
    static readonly string[] shell = { "Progman", "WorkerW", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "TopLevelWindowForOverflowXamlIsland", "ForegroundStaging", "MultitaskingViewFrame" };
    public static volatile bool Alive; int lost, checks;
    public void Tick()
    {
        if (gone) return;
        Alive = true; Ring();
        IntPtr fg = Native.GetForegroundWindow();
        string cls = Native.Class(fg);
        if (panel == null || fg == IntPtr.Zero || Native.Mine(fg) || panel.Hold) lost = 0;
        else if (++lost > 2) { lost = 0; panel.Close(); } // it never got the focus, so it would not notice clicks elsewhere either
        if (menu != null && menu.IsOpen && fg != hwnd && Native.GetForegroundWindow() != IntPtr.Zero && !menu.IsMouseOver) menu.IsOpen = false;
        if (fg != IntPtr.Zero && cls != "Shell_TrayWnd" && !All.Any(d => d.hwnd == fg || d.panel != null)) lastActive = fg;

        if (main == null) { Feel.Calm(Game()); if (++checks % 10 == 0) Pointer.Check(S, PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11); }
        int was = away; Look();
        if (away == 2) { if (was == 2 && IsVisible) Vanish(); Fx.Rest(); return; } // no frames were drawn behind the game, so the way down never ended

        if (main == null && Replaces)
        {
            Native.POINT p; Native.GetCursorPos(out p);
            if (peekUntil > DateTime.Now) { if (p.Y > scr.Bottom - 350 && p.X > scr.Left + scr.Width / 2) peekUntil = DateTime.Now.AddSeconds(3); }
            else if (peeking) { Taskbar.Hide(); foreach (var d in All) { d.peeking = false; d.Place(); } }
        }

        if (Sliding) return; // nothing else to do while it moves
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
                var it = items[i]; var old = order.FirstOrDefault(o => o.Tile != null && o.Icon.Source != null && o.Pin == it.Pin && o.Exe == it.Exe && o.Aumid == it.Aumid);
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
            Ease(a.Dot, active ? 14 : 4, 0);
            ToolTipService.SetIsEnabled(a.Tile, a.Windows.Count == 0); // open apps show a preview instead
        }
        preview.Check(); if (main == null) OfferUpdate();
        if (away == 0 && tick % 4 == 0) UpdateWidgets(); // nobody sees them while the bar is away
        if (away == 0 && tick % 2 == 0) { if (Leads) PollMedia(); foreach (var w in live) if (w.Second != null) w.Second(); }
        if (++tick % (WeatherNote == "Weather offline" ? 20 : 600) == 0 && Leads && (Forecast == null || Forecast.At < DateTime.Now.AddMinutes(-30))) LoadWeather();
    }
    static int Rank(List<AppItem> old, AppItem a)
    {
        int i = old.FindIndex(o => o.Matches(a.Exe, a.Aumid));
        return i < 0 ? 999 : i;
    }

    // ---------- our own Start, search, calendar... ----------
    GlassPanel panel; string panelKind;
    void Dismiss() { if (panel != null && !panel.Hold) panel.Close(); }
    Button searchTile = new Button();
    public double Cpu;
    public void Toggle(string kind)
    {
        bool same = panel != null && panelKind == kind && !panel.Leaving;
        if (panel != null) { var old = panel; panel = null; if (!old.Leaving) old.Close(); }
        preview.Leave();
        if (same) return;
        if (away == 1) Go(0);
        if (menu != null) menu.IsOpen = false;
        Button at; if (!anchors.TryGetValue(kind, out at)) at = kind == "search" ? searchTile : null;
        var p = kind == "calendar" ? new CalendarPanel(this, S) : kind == "quick" ? new QuickPanel(this, S) : kind == "system" ? new SystemPanel(this, S) : kind == "tray" ? new TrayPanel(this, S) : kind == "weather" ? new WeatherPanel(this, S) : kind == "ai" ? new AiPanel(this, S) : kind == "note" ? new NotePanel(this, S) : kind == "mixer" ? new MixerPanel(this, S) : kind == "todo" ? new TodoPanel(this, S) : kind == "search" ? new StartMenu(this, S, true) : (GlassPanel)Kept();
        panel = p; panelKind = kind; Wall.Hush(true);
        p.Gone = delegate { if (panel == p) panel = null; Wall.Hush(All.Any(d => d.panel != null)); };
        var from = at ?? startTile; bool there = from != null && from.IsVisible; p.OpenAt(kind == "start" || !there ? Left + Width / 2 : CentreOf(from), there ? CentreOf(from) : Left + Width / 2);
    }
    // The menu is built ahead of time and kept, so the Windows key only has to show it.
    StartMenu kept; readonly DispatcherTimer warm = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(1.5) };
    StartMenu Kept() { return kept ?? (kept = new StartMenu(this, S, false) { Keep = true }); }
    public void WarmMenu() { warm.Stop(); if (!gone && away != 2) preview.Warm(); if (!gone && (S.LaunchFx || S.SwitchStyle != "Off") && away != 2) Fx.Ready(); if (!gone && kept == null && Main.settingsWin == null && away != 2) Kept().Prepare(); }
    void Outdated() // the look has changed: build another one once things are quiet
    {
        if (kept != null) { var k = kept; kept = null; k.Keep = false; k.Close(); }
        warm.Stop(); warm.Start();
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
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Task1 = "Electron taskbar";
    static dynamic Tasks { get { dynamic t = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); t.Connect(); return t.GetFolder("\\"); } }
    // A task at sign-in, as Windows holds everything in the Run key back for a minute or so. Where tasks are not allowed, the Run key.
    public static bool StartsWithWindows
    {
        get
        {
            if (Settings.Testing) return false;
            try { if (Tasks.GetTask(Task1).Enabled) return true; } catch (Exception) { } // there is none
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || k.GetValue("Electron") == null) return false;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) { var off = k == null ? null : k.GetValue("Electron") as byte[]; return off == null || off.Length == 0 || off[0] % 2 == 0; } // odd: turned off in Task Manager
        }
        set
        {
            if (Settings.Testing) return;
            bool task = false;
            try { if (value) { Tasks.RegisterTask(Task1, SignIn(Assembly.GetExecutingAssembly().Location, System.Security.Principal.WindowsIdentity.GetCurrent().Name), 6, null, null, 3, null); task = true; } else Tasks.DeleteTask(Task1, 0); }
            catch (Exception e) { if (value) App.Log(e); }
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (value && !task) k.SetValue("Electron", "\"" + Assembly.GetExecutingAssembly().Location + "\" --boot"); else k.DeleteValue("Electron", false);
        }
    }
    public static string SignIn(string exe, string user) // the defaults would be: low priority, not on battery, stopped after three days
    {
        Func<string, string> x = System.Security.SecurityElement.Escape;
        return "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><UserId>" + x(user) + "</UserId></LogonTrigger></Triggers>" +
            "<Principals><Principal id=\"A\"><UserId>" + x(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
            "<Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>" +
            "<Actions Context=\"A\"><Exec><Command>" + x(exe) + "</Command><Arguments>--boot</Arguments></Exec></Actions></Task>";
    }
    public static bool Welcome(Settings s) // before anything on the PC is touched. False: not now
    {
        var w = (Window)XamlReader.Parse(App.Res("Welcome.xaml")); bool yes = false;
        w.SourceInitialized += delegate { int on = 1; Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4); };
        Application.Current.Resources["AccentBrush"] = B(s.Accent);
        var bar = (Border)w.FindName("Bar"); var styles = (ListBox)w.FindName("Styles"); CheckBox auto = (CheckBox)w.FindName("Auto"), hide = (CheckBox)w.FindName("Away"); var city = (TextBox)w.FindName("City");
        Action show = delegate { bar.Background = Sample(s.Style); };
        styles.SelectedValue = s.Style; styles.SelectionChanged += delegate { s.Pick((string)((ListBoxItem)styles.SelectedItem).Content); show(); }; show();
        hide.IsChecked = s.AutoHide; city.Text = s.City;
        try // their own wallpaper and apps
        {
            ((Border)w.FindName("Desk")).Background = new ImageBrush(Small(Native.Wallpaper())) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception) { } // a plain desktop: the colour in the window's own file
        foreach (var i in s.Pins.Take(7).Select(p => Native.Icon(p, 64)).Where(i => i != null)) ((StackPanel)w.FindName("Icons")).Children.Add(new Image { Source = i, Width = 30, Height = 30, Margin = new Thickness(6, 0, 6, 0) });
        ((Button)w.FindName("Yes")).Click += delegate { yes = true; w.Close(); }; // No closes by itself
        Entrance.Rise(w); w.ShowDialog();
        s.AskedStart = true; if (!yes) return false;
        s.AutoHide = hide.IsChecked == true; s.City = city.Text.Trim(); if (auto.IsChecked == true) StartsWithWindows = true;
        return true;
    }
    static BitmapSource Small(string picture)
    {
        var pic = new BitmapImage(); pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.DecodePixelWidth = 700; pic.UriSource = new Uri(picture); pic.EndInit(); pic.Freeze();
        return pic;
    }
    public void OpenSettings()
    {
        if (main != null) { main.OpenSettings(); return; }
        if (settingsWin != null) { settingsWin.Activate(); return; }
        var w = settingsWin = (Window)XamlReader.Parse(App.Res("Settings.xaml"));
        w.SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(w).Handle; int on = 1, mica = 2; Native.DwmSetWindowAttribute(h, 20, ref on, 4);
            if (Native.DwmSetWindowAttribute(h, 38, ref mica, 4) != 0) return; // Windows 11 only: a hint of the wallpaper in the background
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent; w.Background = B("#99141417"); Native.WholeFrame(h);
        };
        w.Closed += delegate { settingsWin = null; foreach (var d in All) if (d.kept == null) d.warm.Start(); };
        w.MaxHeight = All.Min(d => d.Area.Height) - BarHeight * 2; // centred, so clear of the bar

        ((TextBlock)w.FindName("Version")).Text = "Electron " + Update.Name(Update.Mine);
        // Filled before the settings are connected, so that each list finds its choice.
        var accents = (ListBox)w.FindName("AccentList");
        foreach (var c in new[] { "#34C759 Green", "#0A84FF Blue", "#BF5AF2 Purple", "#FF375F Pink", "#FF9F0A Orange", "#64D2FF Cyan", "#FFFFFF White" })
        {
            var it = new ListBoxItem { Tag = c.Substring(0, 7), Content = new Ellipse { Width = 20, Height = 20, Fill = B(c.Substring(0, 7)) }, ToolTip = c.Substring(8) };
            AutomationProperties.SetName(it, c.Substring(8));
            accents.Items.Add(it);
        }
        Brush desk = B("#24304A"); try { desk = Goo.Ice(new ImageBrush(Small(Native.Wallpaper())) { Stretch = Stretch.UniformToFill }); } catch (Exception) { } // a plain desktop
        foreach (var name in new[] { "Glass", "Liquid metal", "Midnight", "Black", "White" })
        {
            var sp = new StackPanel(); sp.Children.Add(Mini(name, desk, 142, 84));
            sp.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 2), FontSize = 13 });
            var it = new ListBoxItem { Tag = name, Content = sp }; AutomationProperties.SetName(it, name); ((ListBox)w.FindName("StyleList")).Items.Add(it);
        }
        Demo.Fill((ListBox)w.FindName("LaunchList"), "Launch", "Water drop", "Liquid metal", "Portal", "Black hole", "Burn", "Shatter", "Genie", "Line", "Grow", "Zoom", "Ripple", "Off");
        Demo.Fill((ListBox)w.FindName("SwitchList"), "Switch", "Enlarge", "Bubble", "Slide", "Doors", "Blinds", "Off");
        Demo.Fill((ListBox)w.FindName("PanelList"), "Panel", "Liquid", "Slide", "Cascade", "Pop", "Fade", "Spring", "Side", "Off");
        Demo.Fill((ListBox)w.FindName("HoverList"), "Hover", "Calm", "Bouncy", "Jelly", "Flip", "Glow", "Neon", "Off");
        w.DataContext = S;

        var auto = (CheckBox)w.FindName("Autostart");
        auto.IsChecked = StartsWithWindows; auto.Click += delegate { StartsWithWindows = auto.IsChecked == true; };

        var look = (ScrollViewer)w.FindName("Look"); var pool = (ContentControl)w.FindName("Pool"); var host = (Grid)w.FindName("Host"); var pages = (ListBox)w.FindName("Pages"); var pill = (Border)w.FindName("Pill");
        foreach (var p in new[] { "Home \uE80F", "Taskbar", "Look \uE790", "Layout \uE90E", "Animations \uE945", "Widgets \uECA5", "More", "Cursor \uE8B0", "Sounds \uE767", "Wallpapers \uE91B", "General \uE713" })
        {
            if (p.IndexOf(' ') < 0) { pages.Items.Add(new ListBoxItem { IsEnabled = false, Focusable = false, Template = (ControlTemplate)w.FindResource("NavHead"), Content = p }); continue; }
            string name = p.Split(' ')[0]; var g = Glyph(p.Split(' ')[1], 16); g.Margin = new Thickness(0, 0, 14, 0); g.ClearValue(TextBlock.ForegroundProperty);
            var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(g); line.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var it = new ListBoxItem { Tag = name, Content = line }; AutomationProperties.SetName(it, name); pages.Items.Add(it);
        }
        Spring mark = new Spring(0), come = new Spring(0); var at = new TranslateTransform(); var rise = new TranslateTransform(); pill.RenderTransform = at; host.RenderTransform = rise;
        Func<double, bool> glide = delegate(double dt)
        {
            bool busy = false; if (!SystemParameters.ClientAreaAnimation) { mark.X = mark.To; come.X = 0; }
            else for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = mark.Step(dt / n, 520, 42) | come.Step(dt / n, 420, 41);
            at.Y = mark.X; rise.Y = come.X * 22; host.Opacity = 1 - Goo.Clamp(come.X); if (!busy) host.CacheMode = null;
            return busy;
        };
        pages.SelectedIndex = 0;
        var visit = Libraries(w, desk, n => pages.SelectedItem = pages.Items.Cast<ListBoxItem>().First(i => (string)i.Tag == n)); visit("Home");
        pages.SelectionChanged += delegate
        {
            string page = (string)((ListBoxItem)pages.SelectedItem).Tag; bool water = page == "Widgets";
            look.Visibility = water ? Visibility.Collapsed : Visibility.Visible; look.ScrollToTop();
            foreach (var n in new[] { "Home", "Look", "Layout", "Animations", "Cursor", "Sounds", "Wallpapers", "General" }) ((UIElement)w.FindName("Page" + n)).Visibility = n == page ? Visibility.Visible : Visibility.Collapsed;
            pool.Content = water ? new WidgetPage(this, S) : null; // built fresh, so it follows the current look
            visit(page); mark.To = ((UIElement)pages.SelectedItem).TranslatePoint(new Point(), pages).Y; come.X = 1; come.V = 0; host.Opacity = 0; host.CacheMode = Goo.Ice(new BitmapCache(PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice.M11));
            w.UpdateLayout(); Loop.Run(glide); // laid out first, so the first frames are not lost to that
        };
        ((CheckBox)w.FindName("AutoUpdate")).Click += delegate { if (S.AutoUpdate) { quiet = DateTime.MinValue; LookForUpdate(); } else HideNotice(); };
        ((Button)w.FindName("UpdateNow")).Click += delegate { if (found == null) LookForUpdate(); else InstallUpdate(); };
        UpdateNote(updateNote);

        // Any change applies live after a short pause.
        Action changed = delegate { save.Stop(); save.Start(); };
        var beside = new[] { "PageCursor", "PageSounds", "PageWallpapers", "HomeCursor", "HomeSounds", "HomeWall" }.Select(n => (FrameworkElement)w.FindName(n)).Select(p => p.Name.StartsWith("Home") ? (Visual)p.Parent : p).ToArray(); // nothing in there changes the bar
        Action<RoutedEventArgs> route = e => { var from = e.OriginalSource as Visual; if (from != null && beside.Any(p => p.IsAncestorOf(from))) { tune.Stop(); tune.Start(); } else changed(); };
        var root = (StackPanel)w.FindName("Root");
        var styles = (ListBox)w.FindName("StyleList");
        w.Loaded += delegate
        {
            root.AddHandler(RangeBase.ValueChangedEvent, (RoutedPropertyChangedEventHandler<double>)delegate(object o, RoutedPropertyChangedEventArgs<double> e) { route(e); });
            RoutedEventHandler flip = delegate(object o, RoutedEventArgs e) { if (e.OriginalSource is CheckBox) w.Dispatcher.BeginInvoke((Action)delegate { S.Notify(); route(e); }); }; // a switch can be on two pages; not the click, which a screen reader does not make
            root.AddHandler(ToggleButton.CheckedEvent, flip); root.AddHandler(ToggleButton.UncheckedEvent, flip);
            root.AddHandler(Selector.SelectionChangedEvent, (SelectionChangedEventHandler)delegate(object o, SelectionChangedEventArgs e)
            {
                if (e.Source == styles)
                {
                    S.Pick((string)styles.SelectedValue);
                }
                route(e);
            });
            var city = (TextBox)w.FindName("City");
            Action commit = delegate { city.GetBindingExpression(TextBox.TextProperty).UpdateSource(); changed(); };
            city.LostFocus += delegate { commit(); }; w.Closing += delegate { if (city.Text != S.City) commit(); };
            city.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) commit(); };
        };
        Button pick = (Button)w.FindName("PhotoPick"), off = (Button)w.FindName("PhotoOff"); var place = (UIElement)w.FindName("PhotoPlace"); var says = (TextBlock)w.FindName("PhotoText"); string about = says.Text;
        Action wear = delegate { bool on = Photo.File(S) != null; pick.Content = on ? "Change photo" : "Choose a photo"; off.Visibility = place.Visibility = on ? Visibility.Visible : Visibility.Collapsed; };
        pick.Click += async delegate
        {
            var f = new Microsoft.Win32.OpenFileDialog { Title = "Choose a photo for your taskbar", Filter = "Photos|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" };
            if (f.ShowDialog(w) != true) return;
            pick.IsEnabled = false; says.Text = "Getting your photo ready...";
            try { await Wear(f.FileName); says.Text = about; }
            catch (Exception e) { App.Log(e); says.Text = "Electron can't open that picture. Try a JPG or PNG."; }
            pick.IsEnabled = true; wear();
        };
        off.Click += delegate { Bare(); says.Text = about; wear(); };
        System.ComponentModel.PropertyChangedEventHandler told = delegate { wear(); }; S.PropertyChanged += told; w.Closed += delegate { S.PropertyChanged -= told; }; wear();
        ((Button)w.FindName("Uninstall")).Click += delegate { Uninstall(); };
        ((Button)w.FindName("Quit")).Click += delegate { Quit(); };
        ((Button)w.FindName("Reset")).Click += delegate { S.ResetLook(); Photo.Forget(""); changed(); };
        Entrance.Rise(w); w.Show();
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

// Rounded to whole pixels these can end up a hair smaller than they asked for, and WPF then cuts off what rises out of them.
class Open : Button { protected override Geometry GetLayoutClip(Size s) { return null; } }
class OpenGrid : Grid { protected override Geometry GetLayoutClip(Size s) { return null; } }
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

    static readonly string Single = "Electron.Single" + (Settings.Testing ? ".Test" : "");
    public static bool Crashed(int code) { return code < -1; } // Windows' own error codes; not 0 (quit), 1 or -1 (ended by hand)
    class Hand : IDisposable { public Mutex M; public void Dispose() { M.ReleaseMutex(); M.Dispose(); } }
    public static IDisposable Turn() // one copy at a time may hide or restore the Windows taskbar
    {
        var m = new Mutex(false, "Electron.Taskbar"); try { m.WaitOne(); } catch (AbandonedMutexException) { }
        return new Hand { M = m };
    }
    static bool Replaces() // is a copy from another place running, an older version most likely? Then this one takes over.
    {
        IntPtr h = IntPtr.Zero; uint pid; string me = Assembly.GetExecutingAssembly().Location;
        while ((h = Native.FindWindowEx(IntPtr.Zero, h, null, "Electron")) != IntPtr.Zero)
        {
            if (!Native.Class(h).StartsWith("HwndWrapper[Electron")) continue;
            Native.GetWindowThreadProcessId(h, out pid); string exe = Native.ExeOf((int)pid);
            if (exe == "" || string.Equals(exe, me, StringComparison.OrdinalIgnoreCase)) return false;
            var all = Process.GetProcesses().Where(p => string.Equals(Native.ExeOf(p.Id), exe, StringComparison.OrdinalIgnoreCase)).ToList();
            try { Process.GetProcessById((int)pid).Kill(); foreach (var p in all) p.WaitForExit(8000); } catch (Exception e) { Log(e); return false; } // its helper puts the taskbar back first
            Settings.Bring(Path.GetDirectoryName(exe), Settings.Dir);
            return true;
        }
        return false;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--selftest") return SelfTest();
        if (args.Length == 2 && args[0] == "--watch") // helper process: undo everything if the dock dies
        {
            bool again = false;
            try { using (var p = Process.GetProcessById(int.Parse(args[1]))) { var keep = p.Handle; var born = p.StartTime; p.WaitForExit(); again = Crashed(p.ExitCode) && DateTime.Now > born.AddSeconds(60); } } catch (ArgumentException) { }
            using (Turn())
            {
                Mutex next; if (Mutex.TryOpenExisting(Single, out next)) { next.Dispose(); return 0; } // a new copy has taken over already, and the taskbar with it
                for (int i = 0; i < 100 && Taskbar.Real() == IntPtr.Zero; i++) Thread.Sleep(200); // Explorer may be restarting too
                Taskbar.Restore();
            }
            Pointer.Undo();
            if (again) Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--boot") { UseShellExecute = false });
            return 0;
        }
        if (args.Length == 3 && args[0] == "--remove") return Setup.Remove(int.Parse(args[1]), args[2]);
        bool bye = args.Length == 1 && args[0] == "--uninstall"; // from Windows' list of installed apps
        if (!bye && !Setup.Here && Setup.Current) { Setup.Start(""); return 0; } // opened the download again: go to the installed one
        if (args.Length >= 2 && args[0] == "--after") Update.After(int.Parse(args[1])); // just updated
        bool first, dummy;
        var single = new Mutex(true, Single, out first);
        if (!first && Replaces()) for (int i = 0; i < 50 && !first; i++) { single.Dispose(); Thread.Sleep(100); single = new Mutex(true, Single, out first); }
        using (single)
        using (var open = new EventWaitHandle(false, EventResetMode.AutoReset, "Electron.OpenSettings" + (Settings.Testing ? ".Test" : ""), out dummy))
        using (var remove = new EventWaitHandle(false, EventResetMode.AutoReset, "Electron.Uninstall" + (Settings.Testing ? ".Test" : ""), out dummy))
        {
            if (!first) { (bye ? remove : open).Set(); return 0; } // already running: just open its settings
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; Native.Ahead();
            System.Runtime.ProfileOptimization.SetProfileRoot(Settings.Dir); System.Runtime.ProfileOptimization.StartProfile("start.jit"); // remembers what the last start needed and prepares it on another core
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata((int?)240));
            app.Resources = (ResourceDictionary)XamlReader.Parse(Res("Styles.xaml")); Entrance.Setup();
            Wheel.Smooth();
            // The dock starts async work before Run() would set this up; without it, results land on the wrong thread.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { if (e.ExceptionObject is Exception) Log((Exception)e.ExceptionObject); };
            app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e)
            {
                Log(e.Exception); if (e.Exception is System.Runtime.InteropServices.COMException && (e.Exception.HResult & 0xFFFF0000) == 0x88980000) Native.Die(); // drawing is gone for good, after a graphics driver restart for example: start afresh
                e.Handled = true; // one failed click must not take the taskbar down with it
            };
            if (bye) { if (Setup.Confirm()) Setup.Leave(); return 0; }
            var settings = Settings.Load(); bool starts = settings.AskedStart || Dock.StartsWithWindows;
            bool yes = starts || Dock.Welcome(settings); if (!yes && settings.Fresh) return 0; // nothing has been changed yet
            settings.AskedStart = true; open.Reset(); remove.Reset();
            if (yes && !Setup.Here && Setup.Install()) { settings.Save(); Setup.Start("--after " + Process.GetCurrentProcess().Id + (starts ? "" : " new")); return 0; } // from here on the installed one
            bool hello = args.Length == 3 && args[2] == "new"; settings.Fresh |= hello;
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--watch " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            if (!settings.Cursor) Pointer.Undo(); // left by a copy that was ended by hand
            var dock = new Dock(settings);
            app.Exit += delegate { Pointer.Off(); dock.Flush(); foreach (var d in Dock.All) d.Leave(); using (Turn()) Taskbar.Restore(); };
            var wait = ThreadPool.RegisterWaitForSingleObject(open, delegate { app.Dispatcher.BeginInvoke((Action)dock.OpenSettings); }, null, -1, false);
            var wait2 = ThreadPool.RegisterWaitForSingleObject(remove, delegate { app.Dispatcher.BeginInvoke((Action)dock.Uninstall); }, null, -1, false);
            dock.Show(); if (hello) dock.Hello(); if (args.Length == 0 && !settings.Fresh) app.Dispatcher.BeginInvoke((Action)dock.OpenSettings, DispatcherPriority.ApplicationIdle); // opened by hand: show the app, not only the bar
            Apps.Loaded += delegate { app.Dispatcher.BeginInvoke((Action)delegate { dock.EnsureGroups(); if (first) { first = false; dock.Repin(); dock.WidgetsChanged(); app.Dispatcher.BeginInvoke((Action)dock.WarmMenu, DispatcherPriority.ApplicationIdle); } }); };
            Apps.Refresh();
            Tray.Start();
            Task.Run((Action)Setup.Register);
            Task.Run(delegate { if (Dock.StartsWithWindows) Dock.StartsWithWindows = true; }); // points it at this copy, in case an older one was replaced
            app.Dispatcher.BeginInvoke((Action)Fx.Warm, DispatcherPriority.ApplicationIdle);
            WinKey.Start(what => app.Dispatcher.BeginInvoke((Action)delegate { Dock.Summon(what); }));
            app.Run();
            wait.Unregister(null); wait2.Unregister(null);
        }
        return 0;
    }

    static int SelfTest()
    {
        int fail = 0, count = 0;
        Action<bool> ok = delegate(bool b) { count++; if (!b && fail == 0) fail = count; }; // the number of the first check that fails
        var s = Settings.Parse("{\"IconSize\":9999,\"Accent\":\"junk\",\"Style\":\"White\"}");
        ok(s.IconSize == 56 && s.Accent == "#34C759" && s.Style == "White" && s.Radius == 18 && s.AutoHide && s.EdgeWait == 1 && Settings.Parse("{\"EdgeWait\":9}").EdgeWait == 3);
        var hd = new System.Drawing.Rectangle(0, 0, 1920, 1080); Func<int, int, int, int, Native.RECT> box = (l, t, r, b) => new Native.RECT { L = l, T = t, R = r, B = b };
        ok(!Dock.Whole(hd, box(0, 0, 1920, 1080), box(8, 0, 1912, 1072), 0x14C70000) && Dock.Whole(hd, box(0, 0, 1920, 1080), box(0, 0, 1920, 1080), unchecked((int)0x96000000)) // a window as large as the screen is not a game
            && Dock.Whole(hd, box(0, 0, 1920, 1080), box(0, 0, 1920, 1080), 0x14C70000) && !Dock.Whole(hd, box(80, 69, 1296, 1010), box(88, 69, 1288, 1002), 0x14CF0000));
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
        // settings from beside the program move to the data folder, once
        string from = Path.Combine(Settings.Dir, "old"), to = Path.Combine(Settings.Dir, "new"); foreach (var d in new[] { from, to }) if (Directory.Exists(d)) Directory.Delete(d, true);
        Directory.CreateDirectory(Path.Combine(from, "pins")); Directory.CreateDirectory(to); File.WriteAllText(Path.Combine(from, "pins", "a.lnk"), "x");
        File.WriteAllText(Path.Combine(from, "settings.json"), new JavaScriptSerializer().Serialize(new Settings { Gap = 9, Pins = new List<string> { Path.Combine(from, "pins", "a.lnk"), "steam:1" } }));
        Settings.Bring(from, to); File.Delete(Path.Combine(from, "settings.json")); Settings.Bring(from, to);
        var moved = Settings.Parse(File.ReadAllText(Path.Combine(to, "settings.json"))); ok(moved.Gap == 9 && moved.Pins[0] == Path.Combine(to, "pins", "a.lnk") && File.Exists(moved.Pins[0]) && moved.Pins[1] == "steam:1");
        ok(Crashed(unchecked((int)Native.Broken)) && Crashed(unchecked((int)0xE0434352)) && !Crashed(0) && !Crashed(1) && !Crashed(-1));
        var steel = new Settings(); steel.Pick("Liquid metal"); ok(steel.Metal && steel.Opacity == 30 && Settings.Parse(new JavaScriptSerializer().Serialize(steel)).Metal);
        var gl = Glass.Make(new byte[80 * 40 * 4], 80, 40, 12, 5); ok(gl.PixelWidth == 80);
        ok(Settings.Parse("{\"IconSize\":26.7477}").IconSize == 27);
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
        // updates: only a newer Electron.exe from our own releases, with a checksum
        Func<string, string, string> rel = (tag, url) => "{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"notes.txt\"},{\"name\":\"Electron.exe\",\"digest\":\"sha256:ab\",\"browser_download_url\":\"" + url + "\"}]}";
        var up = Update.Read(rel("v1.10", "https://github.com/pattybex/electron-taskbar/releases/download/v1.10/Electron.exe"));
        ok(up.Sha == "ab" && Update.Newer(up.V, new Version(1, 9, 0, 0)) && !Update.Newer(up.V, new Version(1, 10, 0, 0)) && Update.Name(new Version(1, 4, 0, 0)) == "1.4" && Update.Read(rel("v2.0", "https://example.com/Electron.exe")) == null && Update.Read(rel("next", "x")) == null && Update.Read("{\"message\":\"Not Found\"}") == null);
        ok(AppVolume.Matches("Spotify.exe", "Spotify") && !AppVolume.Matches("Spotify.exe", "") && !AppVolume.Matches("Chrome", "Discord"));
        // a preview keeps the shape of its window
        ok(Photo.Cover(4000, 3000, 1500, 150) == new Size(1500, 1125) && Photo.Cover(8000, 100, 1500, 150) == new Size(12000, 150)); // fills the bar, keeps its shape
        string shotAt = Path.Combine(Settings.Dir, "test.png"); using (var b = new System.Drawing.Bitmap(60, 90)) { for (int i = 0; i < 60; i++) b.SetPixel(i, 70, System.Drawing.Color.FromArgb(255, i * 4, 255 - i * 4, 0)); b.Save(shotAt); }
        string own = Photo.Keep(shotAt), ownAt = Path.Combine(Settings.Dir, own); double part = Photo.Best(ownAt, 600, 40);
        using (var b = Photo.Strip(ownAt, 640, 80, part, 20)) ok(b.Width == 640 && b.Height == 80 && part > .5 && part < 1 && Photo.File(new Settings { Photo = own }) == ownAt && Settings.Parse("{\"Photo\":\"..\\\\x.jpg\"}").Photo == "x.jpg");
        Photo.Forget(""); File.Delete(shotAt); ok(!File.Exists(ownAt) && Photo.File(new Settings { Photo = own }) == null);
        ok(Preview.Fit(new Size(1920, 1080), new Rect(10, 10, 192, 200)) == new Rect(10, 56, 192, 108) && Preview.Fit(new Size(50, 50), new Rect(0, 0, 100, 100)) == new Rect(25, 25, 50, 50));
        // an app counts as loaded once something stands still in its window; an empty one gets more time, a film does not hold it up for ever
        Func<double, Func<int, double, int>, double> loaded = (stop, f) => { var pw = new Painted(); for (double at = 0; at < stop; at += .1) { double when = at; if (pw.Feed(at, Enumerable.Range(0, 1296).Select(i => f(i, when)).ToArray())) return Math.Round(at, 1); } return -1; };
        Func<int, double, int> page = (i, at) => i % 7 == 0 ? 0xFFFFFF : 0x202020;
        ok(new Settings().SwitchStyle == "Enlarge" && Settings.Parse("{\"IconSize\":30}").SwitchStyle == "Enlarge" && Settings.Parse("{\"SwitchStyle\":\"Doors\"}").SwitchStyle == "Doors");
        ok(loaded(3, page) <= .2 && loaded(1, (i, at) => 0xFFFFFF) == -1 && loaded(3, (i, at) => 0xFFFFFF) >= 1.8 && loaded(5, (i, at) => at < 1 ? 0xFFFFFF : page(i, at)) >= 1.1);
        ok(loaded(3, (i, at) => i < 200 ? page(i, at) : 0xFFFFFF) >= 1 && loaded(1, (i, at) => i * 40503 + (int)(at * 10) * 7919 & 0xFFFFFF) == -1 && loaded(3, (i, at) => i * 40503 + (int)(at * 10) * 7919 & 0xFFFFFF) > 0);
        // water: a push spreads, then everything comes to rest
        var rp = new Ripple(60, 300, 900, 13); rp.Hit(.5, .03, 400); for (int i = 0; i < 25; i++) rp.Step(.004); ok(Math.Abs(rp.At(.6)) > .01);
        var hill = new Ripple(60, 260, 420, 25, true); for (int i = 20; i < 30; i++) hill.To[i] = 12; bool swings = hill.Step(.004); for (int i = 0; i < 500; i++) hill.Step(.004); ok(swings && !hill.Step(.004) && hill.H[25] > 8); // held hill by a preview it comes to rest too, else it is drawn all the time
        bool moving = true; for (int i = 0; i < 2000; i++) moving = rp.Step(.004); ok(!moving && Math.Abs(rp.At(.5)) < .1);
        ok(Dock.TimeIn("Tokyo", new DateTime(2026, 1, 1, 20, 0, 0, DateTimeKind.Utc)) == new DateTime(2026, 1, 2, 5, 0, 0) && Dock.TimeIn("gone", new DateTime(2026, 1, 1, 20, 0, 0, DateTimeKind.Utc)).Hour == 15);
        ok(Dock.Span(TimeSpan.FromSeconds(1500)) == "25:00" && Dock.Span(TimeSpan.FromSeconds(3661)) == "1:01:01" && Dock.Bytes(2048) == "2 KB" && Dock.SignIn(@"C:\a & b\e.exe", "p").Contains("a &amp; b"));
        // sound waves: one clear note lights up the bar it belongs to, silence none
        var tone = new float[2048]; for (int i = 0; i < tone.Length; i++) tone[i] = (float)(.2 * Math.Sin(2 * Math.PI * 1000 * i / 48000)); var heard = new float[Waves.Count]; double loudest = 0; Waves.Bands(tone, 48000, heard, ref loudest);
        int note = Enumerable.Range(0, heard.Length).OrderByDescending(i => heard[i]).First(); ok(Waves.Edge(note, Waves.Count) <= 1000 && Waves.Edge(note + 1, Waves.Count) >= 1000 && heard[note] == 1 && heard[0] < .2 && heard[Waves.Count - 1] < .2);
        loudest = 0; Waves.Bands(new float[2048], 48000, heard, ref loudest); ok(heard.All(v => v == 0));
        ok(Picker.Hex(Color.FromRgb(52, 199, 89)) == "#34C759" && Settings.Parse("{\"Todos\":[null,{\"Text\":\"a\",\"Done\":true},{\"Text\":\" \"}]}").Todos.Single().Done && Settings.Parse("{\"Todos\":null}").Todos.Count == 0);
        // countdown: the next time the day comes round; a day that is over gives way. The splinters of a pane stay within its frame, and none of it goes missing
        var eve = new DateTime(2026, 12, 25); ok(Dock.Due("Christmas", eve).Value == eve && Dock.Due("Halloween", eve).Value == new DateTime(2027, 10, 31) && Dock.Due("2027-01-31|Exam", eve).Key == "Exam" && Dock.Due("2026-01-31|Exam", eve).Value == new DateTime(2027, 1, 1) && Dock.Due("nonsense|", eve).Key == "New Year");
        var cut = Fx.Cut(new[] { new Point(-10, 5), new Point(5, -10), new Point(20, 5), new Point(5, 20) }, new Rect(0, 0, 10, 10)); double much = 0; for (int i = 0; i < cut.Count; i++) { Point p = cut[i], q = cut[(i + 1) % cut.Count]; much += (p.X * q.Y - q.X * p.Y) / 2; } ok(Math.Abs(Math.Abs(much) - 100) < .001 && Fx.Cut(new[] { new Point(20, 20), new Point(30, 20), new Point(20, 30) }, new Rect(0, 0, 10, 10)).Count == 0);
        ok(Hog.List().Any(p => p.Name.Equals(Path.GetFileName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName), StringComparison.OrdinalIgnoreCase) && p.Memory > 1e6 && p.Time > 0));
        // the click that brings our menu up instead of the one of Windows: always on the same screen, and somewhere that menu does not reach
        var scr = new System.Drawing.Rectangle(-1280, -200, 1280, 1024); var spots = WinKey.Spots(new Native.POINT { X = -640, Y = 500 }, scr); ok(spots[0].X == -640 && spots.All(p => scr.Contains(p.X, p.Y)));
        foreach (var menu in new[] { new System.Drawing.Rectangle(-1000, 0, 760, 824), new System.Drawing.Rectangle(-1280, -200, 860, 1024), new System.Drawing.Rectangle(-1280, -100, 1280, 924) }) ok(spots.Any(p => !menu.Contains(p.X, p.Y)));
        // an effect that is done must be let go by its shared shader, with its pictures
        if (Pane.Works) { WeakReference old = null; ((Action)delegate { var on = new Surface(); var fx = new Blob(); old = new WeakReference(fx); on.Dye(fx); on.Dye(null); })(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); ok(!old.IsAlive); }
        // forecast
        string wj = "{\"utc_offset_seconds\":32400,\"current_units\":{\"wind_speed_10m\":\"mp/h\"},\"current\":{\"time\":\"2026-01-02T10:15\",\"temperature_2m\":4.6,\"apparent_temperature\":1,\"relative_humidity_2m\":80,\"weather_code\":61,\"wind_speed_10m\":9,\"is_day\":1}," +
            "\"hourly\":{\"time\":[\"2026-01-02T09:00\",\"2026-01-02T10:00\",\"2026-01-02T11:00\"],\"temperature_2m\":[1,2,3],\"weather_code\":[0,1,2],\"precipitation_probability\":[0,null,50],\"is_day\":[1,1,1]}," +
            "\"daily\":{\"time\":[\"2026-01-02\"],\"weather_code\":[3],\"temperature_2m_max\":[6],\"temperature_2m_min\":[-1],\"precipitation_probability_max\":[70],\"sunrise\":[\"2026-01-02T08:20\"],\"sunset\":[\"2026-01-02T16:02\"]}}";
        var wx = Weather.Parse(wj, "X"); ok(wx.Hours.Count == 2 && wx.Hours[0].Temp == 2 && wx.WindUnit == "mph" && wx.Days[0].Min == -1 && wx.Sunset.Hour == 16 && (DateTime.Now + wx.Ahead - DateTime.UtcNow.AddHours(9)).Duration().TotalMinutes < 1);
        // the app's three parts: whoever comes from an older version keeps the taskbar and nothing else is on; what is saved can only be something that exists
        var olds = Settings.Parse("{\"IconSize\":30}"); ok(olds.Bar && !olds.Cursor && !olds.Sounds && olds.CursorStyle == "Glass" && olds.Trail == "Comet" && olds.Click == "Ripple" && olds.Sound == "Thock");
        var odd = Settings.Parse("{\"CursorStyle\":\"..\\\\x\",\"CursorColour\":\"..\\\\x\",\"FxColour\":\"red\",\"CursorSize\":9999,\"Trail\":null,\"Sound\":\"?\",\"SoundVolume\":-4}"); ok(odd.CursorStyle == "Windows" && odd.CursorColour == "" && odd.FxColour == "#FF0000" && odd.CursorSize == 225 && odd.Trail == "Off" && odd.Sound == "Thock" && odd.SoundVolume == 0);
        var ani = Pointer.Make("Neon", "arrow", 1, "", true); ok(BitConverter.ToInt32(ani, 4) == ani.Length - 8 && BitConverter.ToInt32(ani, 24) == 96 && Pointer.Make("Dot", "no", 1, "#FF0000", false).Length < ani.Length / 40);
        ok(Taps.Kinds.All(k => new[] { .5, 1, 2 }.All(t => { var w = Taps.Render(k, t == 1, t, 1, 44100); return w.All(v => v >= -1 && v <= 1) && w.Max() > .1 && Math.Abs(w[w.Length - 1]) < .01; })));
        ok(Sparks.Trails.All(k => { var p = new Spray(k, "Off", "", 1, 1); for (int i = 0; i < 90; i++) { p.Move(i * 9, i % 9 * 8, .008); p.Step(.008); } int left = 0; while (p.Step(.008) && left < 400) left++; return left < 200; })); // and then comes to rest
        ok(Sparks.Clicks.All(k => { var p = new Spray("Off", k, "#FF0000", 1, 2); p.Hit(9, 9); bool seen = p.Step(.008); int left = 0; while (p.Step(.008) && left < 400) left++; return seen == (k != "Off") && left < 200; }));
        // wallpapers: each one's drawing is in the program, its colours are colours; what is saved can only be something that exists; the sky is right all day long
        ok(Wall.Kinds.All(k => Wall.Rgb(k.Own) != null && System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceInfo(k.Scene + ".cso") != null) && Wall.Palettes.All(p => Wall.Rgb(p.Split('|')[1]) != null) && Wall.Rgb("#12,x,#000000") == null && Wall.Rgb(null) == null);
        ok(Enumerable.Range(0, 97).All(q => Wall.Sky(q / 4.0).All(v => !float.IsNaN(v) && v >= -2 && v <= 2)) && Wall.Sky(0).SequenceEqual(Wall.Sky(24)));
        var wl = Settings.Parse("{\"WallStyle\":\"gone\",\"WallFps\":\"999\",\"WallDetail\":null,\"WallLooks\":{\"Lava\":{\"Speed\":9999,\"Colours\":\"red\",\"Photo\":\"..\\\\x.jpg\"},\"Silk\":null}}"); ok(!wl.Live && wl.WallStyle == "Silk" && wl.WallFps == "60" && wl.WallDetail == "Automatic" && wl.Paper.Speed == 100 && wl.WallLooks["Lava"].Speed == 300 && wl.WallLooks["Lava"].Colours == "" && wl.WallLooks["Lava"].Photo == "x.jpg" && Settings.Parse("{\"WallLooks\":null}").Paper.Bright == 100);
        return fail;
    }
}
