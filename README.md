# Electron taskbar

A free replacement for the Windows 11 taskbar that moves like liquid.

**[Website](https://pattybex.github.io/electron-taskbar/)** | **[Download Electron.exe](https://github.com/pattybex/electron-taskbar/releases/latest)**

- Slides away while you use an app. Touch the very bottom of the screen to bring it back.
- Live previews that pour out of the icon you point at
- Its own Start menu, search, calendar, weather, volume and app tray
- Widgets you drag onto the bar: music, weather, system, Claude usage and your apps
- Styles, accent colours and a choice of animations, all of which can be turned off

## Install

1. Put `Electron.exe` in a folder of its own. It keeps its settings beside itself.
2. Open it. It is not signed, so Windows may warn you. If you are happy to run it, choose **More info**, then **Run anyway**.
3. To go back, right-click the bar and choose **Quit and restore Windows taskbar**.

It needs 64-bit Windows 11 and shows on your main screen only.

## What it does on your PC

- Hides the Windows taskbar while it runs, and puts it back when it quits or crashes.
- Listens for the Windows key so it can open its own menu. You can turn that off in the settings.
- Looks up the weather from [Open-Meteo](https://open-meteo.com) if you type in a city.
- The Claude widget reads the usage records Claude keeps on your own PC.

## Build it yourself

Run `build.ps1` in PowerShell. It uses the C# compiler that comes with Windows, so there is nothing to install.

Not connected to Microsoft or to the Electron framework.
