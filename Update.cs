using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// New versions come from this project's own releases on GitHub, and nowhere else.
public static class Update
{
    public class Release { public Version V; public string Url, Sha; }
    public const string Page = "https://github.com/pattybex/electron-taskbar/releases/latest";
    const string Files = "https://github.com/pattybex/electron-taskbar/releases/download/", Latest = "https://api.github.com/repos/pattybex/electron-taskbar/releases/latest";
    static readonly string Exe = Assembly.GetExecutingAssembly().Location, Old = Path.Combine(Path.GetDirectoryName(Exe), "Electron.old.exe");
    public static readonly Version Mine = Assembly.GetExecutingAssembly().GetName().Version;
    public static string Name(Version v) { return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : ""); }

    public static Release Read(string json) // null: not a release we could install
    {
        var d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; object tag, assets, x; Version v;
        if (d == null || !d.TryGetValue("tag_name", out tag) || !d.TryGetValue("assets", out assets) || !(assets is IEnumerable) || !Version.TryParse(("" + tag).TrimStart('v', 'V'), out v)) return null;
        foreach (var a in ((IEnumerable)assets).OfType<Dictionary<string, object>>())
        {
            Func<string, string> get = k => a.TryGetValue(k, out x) ? "" + x : "";
            string url = get("browser_download_url"), sha = get("digest");
            if (get("name") == "Electron.exe" && url.StartsWith(Files, StringComparison.Ordinal) && sha.StartsWith("sha256:")) return new Release { V = v, Url = url, Sha = sha.Substring(7) };
        }
        return null;
    }
    public static bool Newer(Version a, Version b) { return new Version(a.Major, a.Minor, Math.Max(0, a.Build)) > new Version(b.Major, b.Minor, Math.Max(0, b.Build)); }
    static WebClient Web() { var w = new WebClient(); w.Headers["User-Agent"] = "Electron-taskbar"; return w; }
    public static Release Look() { using (var w = Web()) return Read(w.DownloadString(Latest)); }
    public static string Fetch(Release r) // where the new program is, once it is proven to be the one GitHub lists
    {
        string to = Path.Combine(Settings.Dir, "Electron.new.exe");
        using (var w = Web()) w.DownloadFile(r.Url, to);
        string sha; using (var s = SHA256.Create()) using (var f = File.OpenRead(to)) sha = BitConverter.ToString(s.ComputeHash(f)).Replace("-", "");
        if (string.Equals(sha, r.Sha, StringComparison.OrdinalIgnoreCase)) return to;
        File.Delete(to); throw new InvalidDataException("The download does not match its checksum");
    }
    public static void Swap(string fresh) // a running program cannot be overwritten, but it can be renamed
    {
        if (File.Exists(Old)) File.Delete(Old);
        File.Move(Exe, Old);
        try { File.Move(fresh, Exe); Process.Start(new ProcessStartInfo(Exe, "--after " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); }
        catch { if (File.Exists(Exe)) File.Delete(Exe); File.Move(Old, Exe); throw; }
    }
    public static void After(int pid) // the version before this one is still on its way out
    {
        try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(20000); } catch (ArgumentException) { }
    }
    public static void Tidy() { foreach (var f in new[] { Old, Setup.OldDownload }) try { if (f != null) File.Delete(f); } catch (Exception) { } } // still in use: the next start tries again
}

// "A new version is out", just above the bar. Never takes the focus.
public class Notice : Window
{
    readonly TextBlock title = Dock.Text("", 15, true, "TextBrush"), text = Dock.Text("", 12.5, false, "SubBrush"); readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
    readonly Spring y = new Spring(1); readonly StackPanel all = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
    IntPtr hwnd; double dpi, top; int left, way;

    public Notice(Dock d, Settings s)
    {
        Title = "Electron update"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false; UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); Width = 330; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.Manual;
        text.TextWrapping = TextWrapping.Wrap; text.Margin = new Thickness(0, 4, 0, 0); foreach (var e in new UIElement[] { title, text, buttons }) all.Children.Add(e); Content = all; all.Opacity = 0;
        Left = SystemParameters.PrimaryScreenWidth - Width - 14; Top = -5000;
        SourceInitialized += delegate
        {
            hwnd = new WindowInteropHelper(this).Handle; var src = HwndSource.FromHwnd(hwnd); src.CompositionTarget.BackgroundColor = Colors.Transparent; dpi = src.CompositionTarget.TransformToDevice.M11;
            Native.Blur(hwnd, GlassPanel.Tone(s)); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000);
            src.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) { if (m != 0x21) return IntPtr.Zero; handled = true; return (IntPtr)3; });
        };
        ContentRendered += delegate
        {
            bool up = s.Position == "Top"; way = up ? -1 : 1; top = up ? d.BarTop + d.BarHeight + 8 : d.BarTop - ActualHeight - 8; left = (int)(Left * dpi); y.To = 0; Loop.Run(Rise);
        };
    }
    bool Rise(double dt)
    {
        bool busy = false; for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = y.Step(dt / n, 300, 34);
        if (!SystemParameters.ClientAreaAnimation) { y.X = 0; busy = false; }
        all.Opacity = 1 - Goo.Clamp(y.X); Native.SetWindowPos(hwnd, (IntPtr)(-1), left, (int)Math.Round((top + way * 46 * y.X) * dpi), 0, 0, 0x11);
        if (y.To == 1 && (y.X > .97 || !busy)) { Close(); return false; }
        return busy;
    }
    public void Leave() { y.To = 1; Loop.Run(Rise); }
    public void Say(string head, string body, params KeyValuePair<string, Action>[] choices)
    {
        title.Text = head; text.Text = body; buttons.Children.Clear(); AutomationProperties.SetName(this, head + ". " + body);
        foreach (var c in choices)
        {
            var act = c.Value; var b = new Button { Content = c.Key, Focusable = false, Style = (Style)Application.Current.Resources["Chip"] }; AutomationProperties.SetName(b, c.Key);
            if (buttons.Children.Count == 0) { b.SetResourceReference(BackgroundProperty, "AccentBrush"); b.Foreground = Brushes.Black; }
            b.Click += delegate { act(); }; buttons.Children.Add(b);
        }
        buttons.Visibility = choices.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}

public partial class Dock
{
    Update.Release found; Notice notice; DateTime quiet; bool looking, updating; string updateNote = "";
    readonly DispatcherTimer updates = new DispatcherTimer { Interval = TimeSpan.FromSeconds(40) }; // first look soon after the start, then a few times a day
    void UpdateSetup()
    {
        updates.Tick += delegate { updates.Interval = TimeSpan.FromHours(6); if (S.AutoUpdate) LookForUpdate(); };
        updates.Start();
        Task.Run(delegate { Thread.Sleep(30000); Update.Tidy(); });
    }
    async void LookForUpdate()
    {
        if (looking || updating) return;
        looking = true; UpdateNote("Looking for a new version...");
        try
        {
            var r = await Task.Run((Func<Update.Release>)Update.Look);
            found = r != null && Update.Newer(r.V, Update.Mine) ? r : null;
            UpdateNote(found == null ? "You have the newest version" : "Version " + Update.Name(found.V) + " is out"); OfferUpdate();
        }
        catch (Exception e) { if (!(e is WebException)) App.Log(e); UpdateNote("Could not check. Are you online?"); }
        looking = false;
    }
    void UpdateNote(string text)
    {
        updateNote = text; if (settingsWin == null) return;
        ((TextBlock)settingsWin.FindName("UpdateText")).Text = "You have version " + Update.Name(Update.Mine) + (text == "" ? "" : ". " + text) + (text == "" || text.EndsWith("?") || text.EndsWith(".") ? "" : ".");
        var b = (Button)settingsWin.FindName("UpdateNow"); b.Content = found == null ? "Check now" : "Update to " + Update.Name(found.V); b.IsEnabled = !updating;
    }
    void OfferUpdate() // comes and goes with the bar, so never over a game; without a bar it asks for itself
    {
        if (found == null || (S.Bar ? away != 0 : Game()) || notice != null || panel != null || !S.AutoUpdate || Sliding || DateTime.Now < quiet) return;
        notice = new Notice(this, S);
        notice.Say("Electron " + Update.Name(found.V) + " is out", "You have " + Update.Name(Update.Mine) + ". Updating takes a few seconds and keeps your settings.",
            new KeyValuePair<string, Action>("Update now", InstallUpdate), new KeyValuePair<string, Action>("Later", delegate { quiet = DateTime.Now.AddDays(1); HideNotice(); }));
        notice.Show();
    }
    void HideNotice() { if (notice != null && !updating) { notice.Leave(); notice = null; } }
    async void InstallUpdate()
    {
        if (found == null || updating) return;
        updating = true; UpdateNote("Downloading..."); if (notice != null) notice.Say("Updating Electron", "Downloading version " + Update.Name(found.V) + "...");
        try
        {
            string fresh = await Task.Run(() => Update.Fetch(found));
            Flush(); Update.Swap(fresh); Quit();
        }
        catch (Exception e)
        {
            App.Log(e); updating = false; UpdateNote("The update did not work. Your version is unchanged.");
            if (notice != null) notice.Say("The update did not work", "Your version is unchanged. You can also get the new one from the website.",
                new KeyValuePair<string, Action>("Open website", delegate { HideNotice(); quiet = DateTime.Now.AddDays(1); Process.Start(Update.Page); }), new KeyValuePair<string, Action>("Later", delegate { quiet = DateTime.Now.AddDays(1); HideNotice(); }));
        }
    }
}
