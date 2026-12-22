# Builds Electron.exe with the C# compiler that ships with Windows; nothing to install.
Set-Location $PSScriptRoot
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$md = 'C:\Windows\System32\WinMetadata'
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:Electron.exe /win32icon:Electron.ico `
  /lib:"$fw\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll `
  /r:UIAutomationTypes.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Data.dll `
  /r:$md\Windows.Devices.winmd /r:$md\Windows.Media.winmd /r:$md\Windows.Foundation.winmd /r:$md\Windows.Storage.winmd `
  /r:"$fw\System.Runtime.dll" /r:"$fw\System.Runtime.WindowsRuntime.dll" `
  /r:"$fw\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"$fw\System.Threading.Tasks.dll" `
  /resource:Styles.xaml,Styles.xaml /resource:Settings.xaml,Settings.xaml /resource:Welcome.xaml,Welcome.xaml /resource:Uninstall.xaml,Uninstall.xaml Electron.cs Native.cs Panels.cs Sys.cs Fx.cs Liquid.cs Widgets.cs Tray.cs Ai.cs Preview.cs Carry.cs Extra.cs Update.cs Demo.cs Setup.cs Screens.cs
if ($LASTEXITCODE) { exit 1 }
$env:ELECTRON_DATA = "$env:TEMP\electron-selftest" # not the real settings
$p = Start-Process .\Electron.exe '--selftest' -Wait -PassThru
"self-test exit code: $($p.ExitCode) (0 = pass)"
