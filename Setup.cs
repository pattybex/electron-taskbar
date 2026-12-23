using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;

// The one file people download puts itself in place, and takes everything away again.
public static class Setup
{
    static readonly string Mark = Settings.Testing ? " test" : "", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Electron taskbar" + Mark;
    static readonly string Folder = Settings.Testing ? Path.Combine(Settings.Dir, "program") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Electron taskbar");
    static readonly string Link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Electron" + Mark + ".lnk"), OldLink = Path.Combine(Path.GetDirectoryName(Link), "Electron taskbar" + Mark + ".lnk"); // as it was called up to 1.7
    static readonly string Me = Assembly.GetExecutingAssembly().Location;
    public static readonly string Exe = Path.Combine(Folder, "Electron.exe");
    public static bool Here { get { return Same(Me, Exe); } }
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool Ours(string file) { return File.Exists(file) && FileVersionInfo.GetVersionInfo(file).ProductName == "Electron taskbar"; }
    public static bool Current { get { try { return Ours(Exe) && AssemblyName.GetAssemblyName(Exe).Version >= Update.Mine; } catch (Exception) { return false; } } } // this version or a newer one is installed already
    static string Downloaded { get { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue("Downloaded") as string; } }
    public static string OldDownload { get { string f = Downloaded == null ? null : Path.Combine(Path.GetDirectoryName(Downloaded), "Electron.old.exe"); return f != null && Ours(f) ? f : null; } } // left by a version that updated itself before it was installed
    public static void Start(string args) { Process.Start(new ProcessStartInfo(Exe, args) { UseShellExecute = false }); }

    public static bool Install()
    {
        for (int i = 0; ; i++)
            try
            {
                Directory.CreateDirectory(Folder); File.WriteAllBytes(Exe, File.ReadAllBytes(Me)); // not Copy: that would take along the "from the internet" mark, and Windows would warn again at every start
                using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("Downloaded", Me); Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // the icon may be a new one
                return true;
            }
            catch (Exception e) { if (i < 10) { Thread.Sleep(300); continue; } App.Log(e); return false; } // the version before may still be closing. Otherwise it simply runs from where it is
    }
    public static void Register() // in the Start menu and in Windows' list of installed apps
    {
        try
        {
            if (!Here) return;
            dynamic l = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(Link); l.TargetPath = Exe; l.Description = "Taskbar, cursor, click sounds and live wallpapers"; l.Save(); File.Delete(OldLink);
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                k.SetValue("DisplayName", "Electron"); k.SetValue("DisplayIcon", Exe); k.SetValue("DisplayVersion", Update.Name(Update.Mine)); k.SetValue("Publisher", "pattybex"); k.SetValue("InstallLocation", Folder);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024));
            }
        }
        catch (Exception e) { App.Log(e); }
    }

    public static bool Confirm()
    {
        var w = (Window)XamlReader.Parse(App.Res("Uninstall.xaml")); bool yes = false;
        w.SourceInitialized += delegate { int on = 1; Native.DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(w).Handle, 20, ref on, 4); };
        ((Button)w.FindName("Yes")).Click += delegate { yes = true; w.Close(); };
        Entrance.Rise(w); w.ShowDialog();
        return yes;
    }
    public static void Leave() // a program cannot delete itself, so a copy in the temporary folder does it once we are gone
    {
        string to = Path.Combine(Path.GetTempPath(), "Electron-uninstall-" + Process.GetCurrentProcess().Id + ".exe"); File.WriteAllBytes(to, File.ReadAllBytes(Me));
        Dock.StartsWithWindows = false;
        Process.Start(new ProcessStartInfo(to, "--remove " + Process.GetCurrentProcess().Id + " \"" + Me + "\"") { UseShellExecute = false });
    }
    static bool Try(Action a) { for (int i = 0; i < 40; i++) { try { a(); return true; } catch (Exception) { Thread.Sleep(250); } } return false; }
    public static int Remove(int pid, string exe)
    {
        Update.After(pid);
        for (int i = 0; i < 60 && Process.GetProcesses().Any(p => Same(Native.ExeOf(p.Id), exe)); i++) Thread.Sleep(250); // its helper puts the Windows taskbar back
        for (int i = 0; i < 60 && File.Exists(Taskbar.Marker); i++) { using (App.Turn()) Taskbar.Restore(); if (File.Exists(Taskbar.Marker)) Thread.Sleep(250); }
        Pointer.Undo(); bool clean = true;
        foreach (var f in new[] { exe, Exe, Downloaded, OldDownload, Path.Combine(Path.GetDirectoryName(exe), "Electron.old.exe") }.Where(f => f != null).Distinct(StringComparer.OrdinalIgnoreCase)) if (Ours(f)) clean &= Try(() => File.Delete(f)); // only ever our own program
        File.Delete(Link); File.Delete(OldLink); Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
        clean &= Try(() => { if (Directory.Exists(Settings.Dir)) Directory.Delete(Settings.Dir, true); });
        if (!Settings.Testing) MessageBox.Show(clean ? "Electron is uninstalled and your normal Windows taskbar is back." : "Electron is uninstalled, but a file was in use. After a restart you can delete this folder:\n" + Settings.Dir, "Electron");
        Process.Start(new ProcessStartInfo("cmd.exe", "/c for /l %i in (1,1,15) do if exist \"" + Me + "\" (ping -n 2 127.0.0.1 >nul & del \"" + Me + "\")") { CreateNoWindow = true, UseShellExecute = false }); // and the copy itself
        return clean ? 0 : 1;
    }
}
