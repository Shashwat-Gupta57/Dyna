# Architecture

C# on .NET 10 with WPF. One package: NAudio.Wasapi, for the loudness and for VLC. The look and motion are Snipper's, with the same values.

## Why this framework

| Option | Verdict |
|---|---|
| **C# / .NET 10 / WPF** | Snipper's springs, island and styles carry over. Win32 and Windows Runtime APIs are called directly. Both apps can later share one library. |
| C++ / DirectComposition | Smoothest and leanest, but everything visible would be written again |
| WinUI 3 | Poor fit for transparent, click-through overlays; adds the Windows App SDK |
| Electron / Tauri | A browser engine in memory all day, and native helpers for every system API |

## How it works

- A timer looks at the mouse every 60 ms. A mouse hook would sit in the path of every mouse movement, and an invisible window at the edge would take clicks meant for browser tabs.
- Windows reports changes of the battery, the charger and the network. While the island is open, the status is also read every second, because a weaker signal or a new minute is not reported.
- Every opening gets a new window, because leaving ends in held animations. One is built and discarded at start, so that the first opening finds its code loaded.
- The Wi-Fi is the connected wireless profile, not the internet connection, which may be a VPN. The network's name is never read.
- It does not open over full-screen apps, games or presentations. Notifications do, when Windows shows them there.
- A notification comes before the status, and the status before music.

## Names

The states are called islands: the **status**, **audio** and **notification** island, each **sleek** or **expanded**, and the **charging** island, which is only sleek. The expanded status island is `ControlPanel` in the code.

## Music

- Every app that plays has its own audio island, in the order they came (`AudioSources`). The first lives in the main island (`Bar`), the others in a `Slot` next to it. All are in one window, so that they move aside for each other. Only one is expanded at a time, and the others go while the main island shows something else.
- A browser reports only one of its tabs to Windows, so without the extension two tabs of one browser are one audio island.
- VLC must get its commands sent, not posted: 3.0.24 crashes on a posted `WM_APPCOMMAND`.

### Chrome extension

`page.js` (in the page) -> `relay.js` -> `background.js` -> `DynaLink.exe` (started by Chrome, native messaging) -> pipe `Dyna.Media.<session>` -> `BrowserTabs.cs`, and the same way back for the controls.

- While a browser's extension reports tabs, what Windows says about that browser is dropped. A song that was first heard of through Windows keeps its island (`AudioSources.Report`).
- `page.js` reports straight from the events of the player. Timers run only once a second in tabs that are not seen.
- Covers are loaded and drawn anew as small JPEGs by the extension, so no file of a website reaches Dyna.
- Chrome on Windows accepts extensions from other programs only out of its Web Store, and then still asks. Policies would force one in, but only on managed PCs. So the extension is loaded unpacked from `Programs\Dyna\Browser`, by the user. Its id follows from `key` in `manifest.json`. In the Web Store it gets another id, which then has to be added to `allowed_origins` in `BrowserSetup`.
- An update of Dyna replaces these files; Chrome takes the new ones at its next start.

- Apps report what they play to Windows (`GlobalSystemMediaTransportControlsSessionManager`), and Dyna sends the controls back the same way. For a browser this is the title the page gives, not the tab.
- Chrome signals a new song up to 20 seconds late, or never (measured 2026-12-20), while Windows already has its name. So the names are also read twice a second, which takes about 1 ms.
- VLC 3 reports nothing. Its window title, its sound session and the media keys are used instead, so there is no position.
- Other apps that only make sound are not shown.
- The bars follow the loudness of everything the PC plays, each in its own random way, also with several audio islands. They are not a spectrum.
- One spring (`Openness` in `AudioView`) moves the size, the cover and the bars together.

- A long title is drawn once as a picture and moved with the screen's refresh (`Pulse`), at most 60 times a second.

## Bluetooth devices

- A `DeviceWatcher` over the paired devices, classic and low energy. Its filter must contain `IssueInquiry:=False`, or Windows searches the air for new devices the whole time.
- Mice, keyboards, gamepads and phones say what they are. Earbuds, headphones, headsets and wireless microphones mostly all report "headset" (class 4/1), so for sound the name decides, and without a telling name the settings ask.
- A device is known by its name, also in `settings.json`. A headset has one entry for each kind of Bluetooth, and a mouse gets a new address with every pairing. Two devices with the same name therefore count as one.
- A connection is shown unless the device was there within the last 30 seconds, or 10 minutes for those that disconnect when idle, such as mice.

## Control panel

- Wi-Fi and Bluetooth: `Windows.Devices.Radios`. Volume: Core Audio. Brightness: the `\\.\LCD` device, for the built-in screen only.
- Airplane mode has no public API. `IRadioManager` is the undocumented one Windows uses itself; if it goes away, the button is disabled.
- System mode: from an extension, or else Windows' own power modes. See [EXTENSIONS.md](EXTENSIONS.md). On ASUS laptops Armoury Crate publishes the mode in `HKLM\SOFTWARE\ASUS\Armoury Crate Service\ThrottlePlugin\External` (`SelectedMode`: 2 Silent, 4 Performance, 8 Turbo, 16 Manual), read-only for others. The extension sends the signal of Fn+F5, about 35 ms for each mode on the way. Writing the mode to the hardware directly would leave Armoury Crate, its power plans and its fan curves behind.
- The panel is read when the island opens, before it is clicked. Filled in later, it would grow while it opens.
- Sleep: `SetSuspendState`, or turning the screen off where modern standby refuses it.

## Notifications

- `UserNotificationListener` works without package identity, except for its event, which fails with 0x80070490.
- So the box is the signal: Windows keeps one window for it and uncloaks it. It is found by its program, ShellExperienceHost, and its width, because its title is translated. Only then is the list read. This also keeps Windows' own rules.
- The box is hidden by making that window fully transparent, also for the mouse. No setting of Windows is changed.
- There is no documented way to keep another app's box from appearing, and administrator rights would not add one.
- Phone Link sends the same notification several times within seconds; repeats within 10 s are dropped.
- Desktop apps give no logo there; their icon comes from the Start menu's folder.

## Dyna and Snipper

Snipper is an extension of Dyna and has priority: it is always above Dyna and can capture it.

- Dyna must not hide itself from captures (`SetWindowDisplayAffinity`).
- When Dyna opens, it goes directly below the lowest topmost window whose title starts with "Snipper". Snipper has to keep such titles.
- `Motion.cs`, `Island.cs` and the styles are copies, trimmed to what Dyna uses. They should become one shared library when the two are packaged together.

## Files

| File | What it holds |
|---|---|
| `Dyna.App/App.xaml` | Colours and styles |
| `Dyna.App/App.xaml.cs` | Start, tray icon, opening and leaving |
| `Dyna.App/IslandWindow` | The island and its items |
| `Dyna.App/Island.cs`, `Motion.cs` | The shape, its springs and animations |
| `Dyna.App/Orbit.cs` | The light that runs around the island when the charger is connected |
| `Dyna.App/AudioSources.cs`, `AudioView`, `Slot.cs` | Which audio islands there are, what is in one, and the room for those next to the first |
| `Dyna.App/Media.cs` | What is playing, controls, loudness, VLC |
| `Dyna.App/Bars.cs`, `Marquee.cs` | The moving bars; text that runs past when it is too long |
| `Dyna.App/ControlPanel`, `Level.cs`, `ModeGlyph.cs` | The control panel, its sliders, and the moving drawings of the modes |
| `Dyna.App/Controls.cs`, `WindowsModes.cs` | The Windows calls behind it |
| `Dyna.App/Extensions.cs` | Finding, loading and choosing extensions |
| `Dyna.Extensions/IExtension.cs` | What an extension has to provide |
| `Dyna.Asus/AsusExtension.cs` | The modes of Armoury Crate |
| `Dyna.App/SetupWindow`, `PcCheck.cs` | The setup, and what works on this PC |
| `Dyna.App/BrowserTabs.cs`, `BrowserSetup.cs`, `BrowserWindow` | What browser tabs play; putting the extension in place; the guide for adding it |
| `Dyna.Browser/`, `Dyna.Link/Program.cs` | The Chrome extension, and its connection to Dyna |
| `Dyna.App/Installer.cs`, `Dyna.Unins/Program.cs` | Installing and uninstalling, the same way as Snipper |
| `Dyna.App/GitHub.cs` | Finding the newest release of Dyna or Snipper, downloading and checking it |
| `Dyna.App/Updater.cs` | Dyna's own updates: the downloaded exe replaces the installed one through the setup |
| `Dyna.App/SnipperSetup.cs` | Installing Snipper without its windows |
| `Dyna.App/CardWindow.cs` | Cards and rows, for the settings and the setup |
| `Dyna.App/Settings.cs`, `SettingsWindow` | Settings, in `%APPDATA%\Dyna\settings.json` |
| `Dyna.App/PanelEditor.cs` | The control panel in the settings, with parts that can be dragged into another order |
| `Dyna.App/Segmented.cs`, `Frameless.cs` | From Snipper: a row of choices, and windows without a title bar |
| `Dyna.App/StatusIcons` | Wi-Fi and battery, used in two sizes |
| `Dyna.App/Notices.cs` | Reading notifications, finding one-time passwords |
| `Dyna.App/Devices.cs` | Bluetooth devices: what they are, their icons, when they connect |
| `Dyna.App/Status.cs` | Reads battery, charger and Wi-Fi |
| `Dyna.App/Triggers.cs` | When to open, leave and announce; no Windows calls, so it can be tested |
| `Dyna.App/Desktop.cs` | Monitors, mouse, window order, full-screen check |
| `Dyna.Tests/Program.cs` | Tests |

## Later

Nothing here is built. The shape of a module should be decided when the second one is made.

| Feature | Windows API | Notes |
|---|---|---|
| Camera, microphone, location in use, and by which app | `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore`, watched with `RegNotifyChangeKeyValue` | `LastUsedTimeStop` should be 0 while in use. Not documented by Microsoft; not yet tested live. |
| Volume, muting the microphone | Core Audio, through NAudio | |
| Battery of Bluetooth devices | `Windows.Devices.Enumeration` | Not every device reports it |
