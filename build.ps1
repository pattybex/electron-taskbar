# Builds Electron.exe with the C# compiler that ships with Windows; nothing to install.
Set-Location $PSScriptRoot
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$md = 'C:\Windows\System32\WinMetadata'
# The glass is a small program for the graphics card, compiled with the compiler that is part of Windows.
Add-Type @'
using System; using System.IO; using System.Runtime.InteropServices;
[ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IBlob { [PreserveSig] IntPtr Data(); [PreserveSig] IntPtr Size(); }
public static class Hlsl
{
    [DllImport("d3dcompiler_47")] static extern int D3DCompile(byte[] src, IntPtr n, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IBlob code, out IBlob err);
    public static void Compile(string from, string to, string before = null, string entry = "main", string target = "ps_3_0")
    {
        var s = System.Text.Encoding.ASCII.GetBytes((before == null ? "" : File.ReadAllText(before)) + File.ReadAllText(from)); IBlob c, e;
        if (D3DCompile(s, (IntPtr)s.Length, from, IntPtr.Zero, IntPtr.Zero, entry, target, 1 << 15, 0, out c, out e) != 0) throw new Exception(Marshal.PtrToStringAnsi(e.Data()));
        var b = new byte[(int)c.Size()]; Marshal.Copy(c.Data(), b, 0, b.Length); File.WriteAllBytes(to, b);
    }
}
'@
foreach ($n in "Glass", "Drop", "Blob", "Portal", "Genie", "Hole", "Burn") { [Hlsl]::Compile("$PSScriptRoot\$n.hlsl", "$PSScriptRoot\$n.ps") }
foreach ($n in "Glass", "Drop", "Blob") { [Hlsl]::Compile("$PSScriptRoot\$n.hlsl", "$PSScriptRoot\$($n)Metal.ps", "$PSScriptRoot\Metal.hlsl") }
# The live wallpapers: every function that returns a picture is one of them.
$scenes = @([regex]::Matches([IO.File]::ReadAllText("$PSScriptRoot\Wall.hlsl"), '(?m)^float4 (\w+)\((?:float4 pos : SV_Position|uint i : SV_VertexID)') | % { $_.Groups[1].Value })
foreach ($n in $scenes) { [Hlsl]::Compile("$PSScriptRoot\Wall.hlsl", "$PSScriptRoot\$n.cso", [NullString]::Value, $n, $(if ($n -eq 'Vert') { 'vs_5_0' } else { 'ps_5_0' })) }
$walls = $scenes | % { "/resource:$_.cso,$_.cso" }
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:Electron.exe /win32icon:Electron.ico `
  /lib:"$fw\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll `
  /r:UIAutomationTypes.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Data.dll `
  /r:$md\Windows.Devices.winmd /r:$md\Windows.Media.winmd /r:$md\Windows.Foundation.winmd /r:$md\Windows.Storage.winmd `
  /r:"$fw\System.Runtime.dll" /r:"$fw\System.Runtime.WindowsRuntime.dll" `
  /r:"$fw\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"$fw\System.Threading.Tasks.dll" `
  /resource:Styles.xaml,Styles.xaml /resource:Settings.xaml,Settings.xaml /resource:Welcome.xaml,Welcome.xaml /resource:Uninstall.xaml,Uninstall.xaml /resource:Glass.ps,Glass.ps /resource:Drop.ps,Drop.ps /resource:Blob.ps,Blob.ps /resource:Portal.ps,Portal.ps /resource:Genie.ps,Genie.ps /resource:Hole.ps,Hole.ps /resource:Burn.ps,Burn.ps /resource:GlassMetal.ps,GlassMetal.ps /resource:DropMetal.ps,DropMetal.ps /resource:BlobMetal.ps,BlobMetal.ps Electron.cs Native.cs Panels.cs Sys.cs Fx.cs Liquid.cs Widgets.cs Tray.cs Ai.cs Preview.cs Carry.cs Extra.cs Update.cs Demo.cs Switch.cs Setup.cs Screens.cs Pane.cs Photo.cs More.cs Cursor.cs Sparks.cs Sound.cs Library.cs Painter.cs Wall.cs Walls.cs $walls
if ($LASTEXITCODE) { exit 1 }
$env:ELECTRON_DATA = "$env:TEMP\electron-selftest" # not the real settings
$p = Start-Process .\Electron.exe '--selftest' -Wait -PassThru
"self-test exit code: $($p.ExitCode) (0 = pass, else the number of the check that failed)"
if ($p.ExitCode) { exit 1 }
