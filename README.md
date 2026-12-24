# Deskori

A personal control center for Windows. Sound, displays, clipboard, screenshots, reminders and PC care in one calm app, with a small panel in the system tray.

![Deskori overview](docs/images/overview.png)

## What it does

- **Sound and media**: device and per-app volume, default device switching, microphone mute, now playing controls
- **Displays**: brightness for monitors and laptops, resolution and refresh rate with automatic undo
- **Tools**: area screenshots, color picker, app launcher, optional global shortcuts
- **Clipboard history**: encrypted for your Windows account. Items marked private by password managers are skipped. Images are optional and off by default
- **PC care**: startup apps, temporary file cleanup, large file finder, drive health
- **Profiles**: change power plan, volume, brightness and microphone together, then restore them
- **Copy text from the screen**: read the words in any picture or window, offline, with the text recognition built into Windows, for the languages you have installed there
- **Sleep timer**: put the PC to sleep or shut it down later, with a one-minute warning you can cancel
- **Smart search**: Ctrl + K finds apps and settings, does sums, converts units ("10 km in miles") and understands "call Sam tomorrow at 5pm"
- **Automation**: apply a profile while an app is open or a device is connected, then put things back, or change things at a set time
- **Notes with checklists, reminders and focus timer**, game launcher, hardware and performance readings

<img src="docs/images/panel.png" width="320" alt="Tray panel with quick switches, volume, brightness and media">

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

There is no account, analytics or cloud sync. Your data is stored in `%LOCALAPPDATA%\Deskori`, and screenshots go to `Pictures\Deskori`. Clipboard history can be turned off or cleared at any time. Settings can save a backup file of everything except clipboard history.

Set the `DESKORI_DATA` environment variable to a full folder path to keep the data somewhere else.
