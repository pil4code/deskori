# Deskori

A personal control center for Windows. Sound, displays, windows, clipboard, screenshots, tasks, reminders, screen recordings and PC care in one calm app, with a small panel in the system tray.

![Deskori overview](docs/images/overview.png)

## What it does

- **Sound and media**: device and per-app volume, default device switching, microphone mute, now playing controls
- **Displays**: brightness for monitors and laptops, resolution and refresh rate with automatic undo
- **Tools**: color picker, app launcher, optional global shortcuts
- **Captures**: screenshots of an area or the whole screen, now or after a few seconds, with an editor for arrows, text, numbers, cropping and hiding private parts. Pin a picture so it stays in front of other windows
- **Recorder**: record a screen, a window or an area with PC sound and, only if you turn it on, your microphone. Voice memos and a simple trim too
- **Window layout**: put open windows side by side, in halves, thirds or quarters, keep one on top, and save an arrangement to restore later
- **File tools**: rename many files with a preview and undo, find duplicates, convert or shrink pictures, check a download against its checksum
- **Tidy up**: sort Downloads or any folder by kind, month or your own rules. You see every move first and can undo it. A shelf collects files from different folders
- **Storage map**: see what fills a drive and what grew since last time
- **Text tools**: snippets you use often, letter case and list clean-up, passwords, QR codes. All made on your PC
- **Clipboard history**: encrypted for your Windows account. Items marked private by password managers are skipped. Images are optional and off by default
- **PC care**: startup apps, temporary file cleanup, large file finder, drive health, a warning when storage or memory is almost full
- **Profiles**: change power plan, volume, brightness and microphone together, then restore them
- **Copy text from the screen**: read the words in any picture or window, offline, with the text recognition built into Windows, for the languages you have installed there
- **Sleep timer**: put the PC to sleep or shut it down later, with a one-minute warning you can cancel
- **Smart search**: Ctrl + K finds apps and settings, does sums, converts units ("10 km in miles") and understands "call Sam tomorrow at 5pm"
- **Automation**: when an app opens, a device connects, you step away, the battery gets low or the clock says so, apply a profile, restore a window layout, open an app and more. Most changes are put back afterwards
- **Tasks**: type "pay rent every month #home", plan today, and see tasks, reminders and habits together
- **Bills**: subscriptions and regular payments with totals, a calendar and free trial warnings. A private list that never pays anything
- **Sticky notes**: put any note on the desktop
- **Screen time**: time per app, gentle limits and break reminders. Off until you turn it on, and never leaves your PC
- **Favorites**: pin the pages you use most to the top of the sidebar
- **Habits**: tick off small daily goals, see your streaks and get one nudge a day if you want it
- **Clock**: several timers at once, a stopwatch with laps, and a world clock for planning calls
- **Focus timer** with calm background sounds that work offline
- **Performance**: live readings, the last 24 hours or 7 days, and data used per day
- **Connection check**: shows whether a problem is your router, finding websites or the internet itself
- **Notes with checklists, reminders** with a month calendar, and a game launcher

<img src="docs/images/panel.png" width="320" alt="Tray panel with quick switches, volume, brightness and media">

| Tasks and your day | Storage map |
| --- | --- |
| ![Tasks for today next to a timeline of the day](docs/images/tasks.png) | ![Map of what fills a drive](docs/images/storage.png) |

## Requirements

Windows 10 version 2004 or newer, or Windows 11, 64-bit. The [WebView2 runtime](https://developer.microsoft.com/microsoft-edge/webview2/) is already part of Windows 11.

Monitor brightness needs DDC/CI, which is a setting in the monitor's own menu.

## Build it yourself

You need [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0) and Node.js 22 or newer. The interface tests use Microsoft Edge.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The app lands in `artifacts\release\Deskori.exe`. Add `-Check` to run the tests first.

| Folder | Contents |
| --- | --- |
| `src/Deskori/Core` | Rules and saved data, no Windows calls |
| `src/Deskori/Windows` | Audio, displays, power, clipboard and other Windows features |
| `src/Deskori` | App window, tray panel and the bridge to the interface |
| `ui` | React interface |
| `tests` | Core and hardware checks. Interface tests are in `ui/tests` |

## Privacy

There is no account, analytics or cloud sync. The connection check contacts your router and the Microsoft test page that Windows uses, only when you start it. Your data is stored in `%LOCALAPPDATA%\Deskori`, screenshots go to `Pictures\Deskori`, screen recordings to `Videos\Deskori` and voice memos to `Music\Deskori`. Screen time keeps app names and minutes, never window titles, websites or text. Clipboard history can be turned off or cleared at any time. Settings can save a backup file with your notes, tasks, reminders, habits, bills, snippets, rules, profiles, window layouts and settings. Clipboard history, screen time and the shelf are not included.

Set the `DESKORI_DATA` environment variable to a full folder path to keep the data somewhere else.
