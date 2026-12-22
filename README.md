<img src="docs/icon.png" width="96" alt="">

# Electron taskbar

A free replacement for the Windows 11 taskbar that moves like liquid.

**[Website](https://pattybex.github.io/electron-taskbar/)** | **[Download Electron.exe](https://github.com/pattybex/electron-taskbar/releases/latest/download/Electron.exe)**

- Slides away while you use an app. Rest the mouse on the very bottom of the screen for a second to bring it back; you choose how long.
- Live previews that come out of the icon you point at as a drop of water, stay tied to the bar and splash back into it, or fall after it when the bar goes down. Also while the menu is open
- Its own Start menu, search, calendar, weather, volume and app tray, which pour out of the bar and back into it
- A bar on every monitor, each hiding only for the apps on its own screen
- Over 30 widgets you drag onto the bar: music, sound waves, a volume mixer for each app, sound output, screen brightness, graphics card, the app that uses your PC the most, ping, to-do list, countdown, water tracker, colour picker, weather, sunrise and sunset, timer, notes, internet speed, Claude usage, your apps and more
- Styles, accent colours and your own photo as the background. **Liquid metal** makes the bar, the previews and the menus molten chrome that flows when something moves and lies still when nothing does
- A choice of animations: apps can open out of a water drop, a drop of liquid metal, a portal, a black hole or like a genie, burn their way through the screen or shatter it like glass, icons can wobble like jelly, flip like a coin or light up like neon, and all of it can be turned off

## Install

1. **[Download Electron.exe](https://github.com/pattybex/electron-taskbar/releases/latest/download/Electron.exe)**. It is the only file you need.
2. Open it. It is not signed, so Windows may show a blue warning. If you are happy to run it, choose **More info**, then **Run anyway**.
3. Pick a style and press **Install**. That is all: Electron puts itself in place and becomes your taskbar. Nothing on your PC changes before that.

## Uninstall

Right-click the bar, open **Electron settings**, and choose **Uninstall** under **General**. You can also find it in Windows under **Settings > Apps > Installed apps**. It deletes the app, its settings and the Electron.exe you downloaded, and brings your normal Windows taskbar back.

It needs 64-bit Windows 11 and shows on every monitor.

## What it does on your PC

- Installs for your account only, in `%LOCALAPPDATA%\Programs\Electron taskbar`, without needing administrator rights. Your settings are in `%LOCALAPPDATA%\Electron taskbar`.
- Hides the Windows taskbar while it runs, and puts it back when it quits. If it crashes, it starts itself again.
- Listens for the Windows key so it can open its own menu. You can turn that off in the settings.
- Starts when you turn on your PC, if you leave that on in the setup. It uses a task called "Electron taskbar" in Task Scheduler, because Windows makes ordinary startup apps wait. You can turn that off in the settings under **General**.
- Looks up the weather from [Open-Meteo](https://open-meteo.com) if you type in a city.
- Asks GitHub a few times a day whether there is a new version, and tells you. It installs one only when you choose **Update now**, and checks the download against the checksum GitHub lists. Turn this off in the settings under **General**.
- The Claude widget reads the usage records Claude keeps on your own PC.
- The ping widget asks 1.1.1.1 (Cloudflare) every two seconds how long an answer takes, only while it is on your bar.
- The sound waves widget listens to what your PC is playing, never to the microphone. Nothing is kept or sent.
- The busiest app widget reads the list of running programs, as Task Manager does. The brightness widget talks to your monitor over its cable; a few monitors, and the built-in screen of most laptops, do not answer.
- The colour picker takes a picture of the screen when you click it, and forgets it once you have picked.

## Build it yourself

Run `build.ps1` in PowerShell. It uses the C# compiler that comes with Windows, so there is nothing to install.

`icon.ps1` draws the app icon.

Not connected to Microsoft or to the Electron framework.
