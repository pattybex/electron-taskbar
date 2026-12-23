<img src="docs/icon.png" width="96" alt="">

# Electron

A free app that makes Windows 11 feel like yours. It has four parts, and you switch on the ones you want: a **taskbar** that moves like liquid, **live wallpapers**, animated **cursors** with trails and click effects, and satisfying **click sounds**.

**[Website](https://pattybex.github.io/electron-taskbar/)** | **[Download Electron.exe](https://github.com/pattybex/electron-taskbar/releases/latest/download/Electron.exe)**

## Taskbar

- Slides away while you use an app. Rest the mouse on the very bottom of the screen for a second to bring it back; you choose how long.
- Live previews that come out of the icon you point at as a drop of water, stay tied to the bar and splash back into it, or fall after it when the bar goes down. Also while the menu is open
- Its own Start menu, search, calendar, weather, volume and app tray, which pour out of the bar and back into it
- A bar on every monitor, each hiding only for the apps on its own screen
- Over 30 widgets you drag onto the bar: music, sound waves, a volume mixer for each app, sound output, screen brightness, graphics card, the app that uses your PC the most, ping, to-do list, countdown, water tracker, colour picker, weather, sunrise and sunset, timer, notes, internet speed, Claude usage, your apps and more
- Styles, accent colours and your own photo as the background. **Liquid metal** makes the bar, the previews and the menus molten chrome that flows when something moves and lies still when nothing does
- A choice of animations: apps can open out of a water drop, a drop of liquid metal, a portal, a black hole or like a genie, burn their way through the screen or shatter it like glass, an app that is already open can grow out of its preview, icons can wobble like jelly, flip like a coin or light up like neon, and all of it can be turned off

## Live wallpapers

- 17 moving wallpapers behind your desktop icons: silk, liquid metal, liquid glass, lava, aurora, a black hole, deep space, neon drive, rain on a window and more. Two of them take your own photo
- Each one keeps its own set-up: ready-made colours or your own, speed, size, brightness, film grain and how much it follows your mouse. They can move with your music, and Horizon follows the time of day
- Light: the graphics card draws them, and they stop by themselves while a game or an app covers the desktop. The glass of the bar shows the wallpaper moving behind it
- Your own Windows wallpaper stays as it is, and is back the moment you turn this off

## Cursor

- A library of 27 animated pointers, 12 trails and 11 click effects. Pick one and it is on; change its size and colour
- No added delay: the pointers are ordinary Windows cursors, which Windows itself draws and moves. Trails and click effects are drawn separately and rest while a game fills the screen

## Click sounds

- 24 sounds, from a deep thock to glass, each in several slightly different takes, with volume and tone. They are worked out by the app, not recordings, and stay quiet while a game fills the screen

## Install

1. **[Download Electron.exe](https://github.com/pattybex/electron-taskbar/releases/latest/download/Electron.exe)**. It is the only file you need.
2. Open it. It is not signed, so Windows may show a blue warning. If you are happy to run it, choose **More info**, then **Run anyway**.
3. Pick a style and press **Install**. That is all: Electron puts itself in place and becomes your taskbar. The wallpapers, the cursor and the sounds are off until you turn them on under **Home**. Nothing on your PC changes before that.

## Uninstall

Open **Electron** from the Start menu, or right-click the bar and choose **Electron settings**, then choose **Uninstall** under **General**. You can also find it in Windows under **Settings > Apps > Installed apps**. It deletes the app, its settings and the Electron.exe you downloaded, and brings your normal Windows taskbar back.

It needs 64-bit Windows 11 and shows on every monitor.

## What it does on your PC

- Installs for your account only, in `%LOCALAPPDATA%\Programs\Electron taskbar`, without needing administrator rights. Your settings are in `%LOCALAPPDATA%\Electron taskbar`.
- Hides the Windows taskbar while it runs, and puts it back when it quits. If it crashes, it starts itself again.
- Shows a live wallpaper in a window of its own behind the desktop icons, only while you have one on. It changes nothing about your Windows wallpaper.
- A wallpaper that moves with your music listens to what your PC is playing, never to the microphone. Nothing is kept or sent.
- Gives Windows its own cursors while the cursor part is on, and has Windows put yours back when you turn it off, quit or uninstall.
- Trails, click effects and click sounds need to know when the mouse moves or a button is pressed. Nothing about it is kept or sent, and nothing listens while they are off.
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
