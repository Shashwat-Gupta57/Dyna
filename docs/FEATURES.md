# Features

What every part of Dyna does, how it behaves, where its code is, and what hasn't been tried. Read this before changing a feature. Where a
place in the code is named, look it up in [CODEMAP.md](CODEMAP.md) for its file and line. Why things are built the way they are is in
[ARCHITECTURE.md](ARCHITECTURE.md); the brands are in [EXTENSIONS.md](EXTENSIONS.md).

Keep this file true: a change to a feature changes its section here, in the same commit.

## Words

- **Island:** what Dyna shows at the edge. Each kind is a *status*, *audio*, *notification*, *charging*, *sensor*, *share* or *call* island, and
  each is **sleek** (small) or **expanded** (large). The expanded status island is `ControlPanel` in the code.
- **Place:** one of 12 spots at the edges of the screen, 3 along each edge (`Place`, `Edge`, `Spot`).
- **Announcing:** opening by itself for a moment, because something happened, without the mouse.

## The whole in one loop

- `App.Tick` runs every 60 ms on the window thread. It asks every source (status, audio, calls, notifications, sensors, sharing, devices,
  sleep, power button) and makes a list of `IslandItem`s that should be on screen now.
- `IslandWindow.Show` takes that list and brings islands in, changes them or takes them away. Each has a `Slot` in one row (or a column at the
  left and right edges) of one window as wide as the monitor, so islands move aside for each other.
- A new window is made for every opening (`App.Create`) and closed when nothing is left (`App.Leave`), because finished animations leave state
  behind.
- `Triggers.cs` has the timing rules without Windows calls, so they are tested: `EdgeTrigger` (open when the mouse rests at the edge, not when it only
  passes), `Stay` (leave 400 ms after the mouse, or 4 s after announcing), `Presence` (music stays 8 s after pausing), `Repeats` (Phone Link sends the
  same notification several times within 10 s), `Announcer` (when to announce battery and Wi-Fi), `Arrivals` (devices that are gone for less
  than 2 s are not told).
- Settings: `Settings` in `%APPDATA%\Dyna\settings.json`, saved on every change. Everything else Dyna keeps is in `%LOCALAPPDATA%\Dyna`.
- Never over full-screen apps, games or presentations (`Desktop.DoNotDisturb`), except calls and notifications that Windows itself shows there.

## Status island

- **Sleek:** time, Wi-Fi with its strength, battery with percent. Green while charging, orange with energy saver, red at 20% and below.
  `StatusView`, `StatusIcons` (also used small inside the audio island), `Status` reads the values (`Status.Read`, `Status.Watch`).
- **Opening:** the mouse rests against the chosen place at the edge (`Place.IsAsked`, `EdgeTrigger`). Not while a button is held, so dragging windows to
  the edge still works. While an audio island is there, the edge doesn't open the status island unless `Settings.StatusWithAudio`.
- **Announcing**, 4 s: charger connected or disconnected, battery falls to 20% and 10%, Wi-Fi lost for more than a short moment or back
  (`Announcer`).
- **Every so often**, 4 s: every 15 min, 30 min, 1 h or a custom number of minutes (`Settings.GlanceMinutes`, 0 = off; set in the setup,
  where it starts at 15, and in Settings > Customisation > Status island). Only when no island is out and no game or film runs; the count starts
  over whenever an island is out (`Glance`).
- **Expanded** (`ControlPanel`): click the sleek one. Brightness and volume sliders (`Level`), system modes (`ModeGlyph`, from the brand's
  extension or Windows), Wi-Fi, Bluetooth, airplane mode, and in the top row phone (recent calls), bell (recent notifications), snowflake (hibernate, with the animation first, only if `Controls.CanHibernate`,
  far left so it isn't hit by mistake; there is no moon since 4.3, so that the row fits) and gear (settings). Three designs (`PanelLook`: Lines, Dials, Slim); parts can be reordered and hidden
  (`PanelEditor`, `Settings.Order`, `Settings.Hidden`).
- Small icons in it: devices that are connected, sensors in use (`StatusIcons`, `IslandWindow.ShowUses`), a green receiver during a call
  (`CallWanted`), a note when music can be brought back.
- **Battery looks:** Full, Detailed, Number (`BatteryLook`); percent and lightning optional.
- **Orientation:** sleek status, audio and charging islands can stand upright (`Settings.Orientation`, `Settings.Upright`).

## Charging island

Connecting the charger shows the battery while a light runs around the edge of the island (`ArrivalView`, `Orbit`). Sleek only.

## Audio islands

- One for every app that plays, and with the browser extension one for every tab (`AudioSources`). Sleek: cover, title (optional,
  `Settings.SongName`) and bars. The more there are, the smaller they get (`AudioView.SleekFor`): first the title goes, then the bars.
- **Expanded** when the mouse rests on it: title, artist, timeline (click to jump), previous, play or pause, next, loop, hide, and the status icons
  that open the expanded status island in its place. One spring moves size, cover and bars together (`AudioView.SetOpenness`).
- **Something new** stays sleek (`Settings.ExpandNewAudio` off); on, it expands for a few seconds (`AudioSources.Introduce`).
- **Leaving:** 8 s after pausing (`Presence`), a gap between songs is bridged. The arrow hides one until it stops (`AudioSources.Hide`).
- **Sources** (`Player` in `Media.cs`): Windows' media sessions; names are also read twice a second because Chrome signals new songs late
  (`Player.Look`). VLC tells Windows nothing, so its window title, its audio session and media keys are used (`Vlc`): no position, no loop.
- **Bars** follow the loudness of the whole PC, each in its own random way (`Bars`, `Loudness`). Long titles scroll (`Marquee`).
- **Loop:** the button on the left (`AudioView.OnLoop`, `Media.Loop`, `Media.Looping`). Three ways, in this order: the extension sets `loop` of the
  player in the page, and keeps it on for the next player of that page (`page.js`); apps that offer repeat to Windows are asked
  (`TryChangeAutoRepeatModeAsync`); everything else that can jump is jumped to the start 0.6 s before its end by Dyna (`AudioSources.Rewind`), and
  started again if it stopped. YouTube Shorts repeat by themselves without `loop`, so there the button looks off and can't stop them. Not for VLC.
- **Mute button pauses:** pressing the speaker mute key pauses what plays; pressing it again resumes only that, not when the volume is turned up
  instead (`MutePause`, `Settings.MutePauses`).

## Browser extension

- `Dyna.Browser/`: Manifest V3. `page.js` runs in the page, finds the player that is heard, reads the page's media session, reports title, artist,
  cover, position, previous/next and `loop`, and does what Dyna asks (toggle, previous, next, seek, loop). `relay.js` passes messages between page
  and extension. `background.js` keeps the tabs and talks to Dyna through `DynaLink.exe` (native messaging), which connects to the pipe of
  `BrowserTabs`.
- Dyna writes the extension's files and the native messaging registration at every start (`BrowserSetup.Register`); browsers take new files at
  their next start.
- Adding it is left to the user (browsers allow no setup to do it): the guide `BrowserWindow` opens the extensions page, says to switch on developer
  mode and to drag the folder in. It notices when the extension connects (`BrowserTabs.Found`).
- The setup has one switch per browser of the Chromium family; afterwards the guides come one after another (`App.GuideThrough`,
  `Settings.BrowsersWanted`). The settings page Extensions lists every browser with Add / Added.
- Firefox and Zen take only signed extensions; the code works there but it isn't signed yet. Manifest version: `Dyna.Browser/manifest.json`.

## Notifications

- Dyna takes Windows' notifications (`Inbox`, `Notices.cs`) and shows them in a notification island (`NoticeView`); Windows' own box is made
  invisible while Dyna runs (`Settings.TakeNotifications`) and given back when it exits.
- Sleek length up to 350% and up to 3 lines, for all apps or per app (`NoticeSize`, `Settings.NoticeSizes`). Click to read all, again to put
  away, ✕ to remove it from Windows' list too. The app's logo does what a click on Windows' own notification does (`NoticeOpen`).
- Buttons of a notification can be pressed (`Inbox.Press`). One-time passwords are shown as "OTP is: 123456 from SENDER".
- Alarms, calls Dyna doesn't recognise (those Phone Link copies from the phone are left out altogether, `Inbox.IsCopiedCall`: the phone and the app on the PC ring by themselves), and notifications Windows keeps open until answered (after 35 s) keep Windows' box.
- Do not disturb and apps switched off in Windows work as before.
- **Bell** in the expanded status island: a notification island with Windows' list of notifications, newest first, up to 30 (`Inbox.Recent`,
  `RecentView`, `RecentItem`). Click one to open it as Windows would (`NoticeOpen.Open`), which also removes it from the list. It reads the list
  itself, so it works also when Windows shows no boxes. Stays 8 s, longer while the mouse is on it. The wheel glides, about two thirds of a row per notch (`SmoothScroll`).
- Dyna only takes a notification when Windows opens its box. If Windows' ShellExperienceHost hangs, no box opens and nothing shows: restarting
  that process (Windows starts it again) fixes it.

## Calls

- **WhatsApp** (2.26, WinUI 3): `CallWindows` is told by Windows when WhatsApp shows a window, hides it at once (see-through and at -20000, out of
  taskbar and Alt+Tab) and reads it with UI Automation. Parts are known by their automation ids, which are the same in every language:
  `CallLayout.Read`. Ringing: `ConvoName`, `AcceptCallButtonText` inside the button to answer, the button to decline right after it. Talking:
  `CallerTextBlock`, `NewEndCallButton`, `NewMicMuteButton`, `NewVideoMuteButton`, `NewScreenShareButton`, `StopSharingButton`.
- **The island** (`CallView`): ringing with photo (cut from WhatsApp's window in memory with `PrintWindow`, `CallWindows.PhotoIn`), red to
  decline, green to answer. Talking: a slim line with name and time; click for mute, camera, share screen, speakers (for the whole PC,
  `AudioOutputs`), full screen (video), show WhatsApp's window, hang up.
- **Video:** a live thumbnail of the hidden window (`LivePicture`, DWM). Small on the left, large when clicked, or the whole screen (`CallScreen`,
  Esc). Clicks on the large picture press what is there in WhatsApp's window (`LivePicture.InSource` → `CallWindows.PressAt`): questions, stop
  sharing, everything. A question opens the island by itself (`Call.Asks`).
- **Name:** while ringing WhatsApp may say "Unknown number"; once talking, the window's name counts.
- **Time:** the one the app shows (`CallLayout.Status`, `Duration`: WhatsApp's `CallStatusText` "0:05", Telegram's second label "00:05"), so it starts when
  the call is connected, not when it was answered. While the app shows words there ("Connecting...", "Reconnecting...", "exchanging encryption keys..."),
  the island shows them instead (`Call.Status`, `IsWaiting`). Without either, as in WhatsApp's small window, it counts from the answer.
- **Hanging up and declining** are checked: Dyna presses, looks whether the call is over (`CallLayout.IsEnd` or the window is gone), presses again up
  to 3 more times, and otherwise shows WhatsApp's window (`CallWindows.Do`, its local `End`). The "call ended" window is closed if Dyna hung up.
- **Small window:** when another window is clicked, WhatsApp makes the call window small without a hang-up button; Dyna keeps it large and, if a
  button is missing, gives the hidden window focus for a moment (`PressIn`), then gives focus back (`Window.Before`).
- **Sharing:** WhatsApp's window is shown while what to share is chosen, and hidden again when a `StopSharingButton` exists.
- **Telegram Desktop** (Qt): the same as WhatsApp, with its own reader (`CallApp.Telegram`, `TelegramLayout`). Its call window is a `Qt…QWindowIcon` titled
  with the caller's name; the main window, titled "Telegram…", is left alone. Its parts are all called by their kind (`Ui::CallButton`, `Ui::FlatLabel`), so
  the buttons are told by their words, in English (Accept, Decline, End Call, Mute, Start Video, Screencast); answering also in `CallWords`' other
  languages. The first label is the name, the second the status ("is calling you...", a time, "hanging up..."). The picture is the square `RpWidget`. Its hidden window stays in its place, see-through and
  click-through, not off the screen (`CallApp.MovesAway`): Qt may stop telling what is in a window there. An app that doesn't answer within 3 s gets its
  window back (`NoAnswer`).
  Telegram asks what to share in a window of its own, so its call window stays hidden then (`CallApp.ShowsToShare`). Its Screencast button keeps its name while
  sharing, but is filled with white: Dyna draws the hidden window in memory once a second and compares that button with another one (`IsFilled`,
  `CallApp.SharingBySight`); nothing is kept. Not yet: a video from the other side.
- **Each app** is a `CallApp` (process, window, reader, end, photo, buttons); the app keeps one `CallWindows` for each (`App.calls`, `Calling`).
- **Recent calls:** the phone in the expanded status island opens an island with the last 50 calls Dyna has seen, newest first: the app's icon
  (from the Start menu, `CallApp.StartId`), who, missed (red), declined, answered or made, and when, with a button to call back (`CallHistory`,
  `PastCall`, `RecentCallsView`, `RecentCallsItem`). Kept only on this PC in `%LOCALAPPDATA%\Dyna\recent-calls.json`, removed by the uninstaller.
  Calling back opens the app for now; pressing its call button for that person, and searching contacts in the apps, need their main windows read first.
- **Others:** only if they send a Windows notification of the scenario `incomingCall` (`CallWords.InNotification`).
- **Notes:** `Settings.CallNotes` writes the structure of call windows to `%LOCALAPPDATA%\Dyna\calls.txt` (names of parts, never who calls). That
  file is how new WhatsApp versions are fixed.
- Switch: `Settings.Calls`, in Notifications.

## Sensor island

- When an app starts to use the microphone, camera or location, a slim line says so once (`SensorWatch`, `SensorView`, `SensorItem`). Read from
  Windows' consent store in the registry; nothing is opened.
- Click for details per app. Microphone: **Stop** mutes that app's audio session at once, and Windows remembers it until Allow
  (`Settings.Microphones`). Camera and location: **Block in Windows** opens the right settings page, **Close app** ends it.
- While something is in use, the status island has a small green icon for it. Newer Insider builds don't name the app for location: "An app".

## Screen time and the time machine

- Off until chosen (`Settings.ScreenTime`). Journals per day in `%LOCALAPPDATA%\Dyna\screentime`, kept 30 days (`ScreenTime.KeptDays`). Only names,
  titles, times and places of windows, **never pictures**; private browser windows are counted, not named.
- Lines are written only when something changes (`ScreenTime.Journal`); markers for start, shutdown, sleep and so on; a power failure is repaired at
  the next start (`ScreenTime.Repair`). Away after 3 minutes without input, except while a film keeps the screen on.
- Page (`ScreenTimePage`): days, apps, windows and tabs, battery over the day (`BatteryChart`), how much battery went while each app was in front
  (`Drain`), and a timeline (`TimelineChart`).
- **Time machine** (`TimeMachineWindow`, `DeskHistory`, `DeskView`, `LaneView`): the desktop of any second of a day, drawn from window places (days
  before 2.7 only know apps). Play at 1×–10×, Space, Esc. Back arrow to the settings.

## Sending to the phone

- **Noticing a drag** (`DragWatch`): Windows gives the mouse to a hidden `CLIPBRDWNDCLASS` window of the program a drag comes from. In Explorer it
  is files; elsewhere a nearly see-through window under the mouse asks what it is (files, a picture from a web page, text).
- **The share island** (`Sharing`, `ShareView`): places to drop on, then progress, then done or the problem with other ways to try.
- **Ways** (`Phones`): Phone Link (the phone as a folder, `Phones.Link`, files sorted by type into `Download/Dyna`, `/Images`, `/Videos` or chosen
  folders, `PhoneRule`), LocalSend (public protocol v2, `LocalSend`), Bluetooth (OBEX push, `ObexPush`).
- **Pictures from web pages** are no files: `Dragged` saves what the browser hands over to `%TEMP%\Dyna\shared` for about an hour.
- **Text:** becomes a file too (`Dragged.TextIn`). Clipboard way: Dyna puts it on Windows' clipboard marked for upload, and Windows passes it on if
  Sync across devices is on (SwiftKey on the phone) or Phone Link can (`Phones.PassesClipboard`, `Phones.Copy`). LocalSend: as a message. Phone
  Link and Bluetooth: as a text file. The text file is deleted once sent.
- Settings page Phone (`PhoneRows.cs`, shared with the setup).

## Bluetooth devices

- A device that connects or disconnects is shown with its icon and name; while connected it has an icon next to the time (`Devices`,
  `ArrivalView`). Kinds from the Bluetooth class and the name (`DeviceKind`); many sound devices call themselves headsets, so the kind and one of
  15 icons can be chosen (`Settings.Devices`, page Bluetooth).

## Sleep

- **Sleep from Dyna:** `Night.Begin(Controls.Sleep)`, from Windows' own Sleep (below), the buttons, or Try it in the settings. The snowflake runs
  `Night.Begin(Controls.Hibernate)`. Every monitor is captured into memory (never saved), covered by a
  window, and one way of darkening plays on it; then the PC sleeps. A key or click runs it backwards and the PC stays awake. At most 15 s after
  sleeping it closes by itself.
- **Real sleep:** PCs with only modern standby must not use `SetSuspendState` (Windows hibernates instead); they switch the screen off
  (`Controls.Sleep`, `Controls.HasOldSleep`).
- **Eleven ways**, each an `IFading` whose picture depends only on the time (so it can run backwards): Letters (`Nightfall`), Dust (`Dust`),
  Blur (`Blurring`), Ripple (`Ripple`), Flash (`DarkFlash`), Shred (`Shredding`), Zip (`Zipping`), Fall (`Falling`), Close (`Closing`), Decay
  (`Decaying`), Disco (`Disco`). Made by `Fading.Make`. **Random** picks one each time, never the same twice in a row, from those not left out
  (`Fading.Next`, `Settings.SleepLeftOut`). Previews in the settings run the same code small (`FadingPreview`).
- **Windows' own Sleep, Hibernate and Shut down** (`SleepWatch`, `PowerAct`, `Settings.SleepEverywhere`): while the Start menu, the Win+X
  menu or the shutdown window of Alt+F4 is in front, mouse and keyboard hooks watch for these and take that click or key; then the animation, then
  `Controls.Sleep`, `Controls.Hibernate` or `Controls.ShutDown` (`InitiateShutdown`, with fast startup when `HiberbootEnabled`, installing updates
  for "Update and shut down"; `shutdown.exe /s` if refused). Restart and sign out are left to Windows. The entries are found by the words Windows
  uses (`SleepWatch.Words`, `ActOf`, strings 3019, 3022, 3013 and 3026 of `shutdownux.dll`); in the Start menu by asking the window under the mouse for its entries (`EntryAt`), because UI Automation's point lookup looks
  through the Start menu.
- **Power button and sleep key** (`PowerButton` in Dyna, `ButtonService` + `ButtonActions` + `ButtonLog` in `Dyna.Power`, `Settings.SleepByButton`):
  the helper service `DynaButton`, installed with one permission, sets the buttons' sleep action to "do nothing" while Dyna is connected and reads
  presses from Windows' ACPI log (event 24). A sleep key that comes as the key VK_SLEEP is taken as a hot key. Windows gets the buttons back when Dyna
  closes, crashes, doesn't answer within 2 s, on the lock screen, while the screen is off, and after a power failure. Closing the lid is not taken.
- **Hibernate:** the snowflake, without animation (`Controls.Hibernate`).
- Off when Windows' animation effects are off (`Motion.Off`) or `Settings.SleepAnimation` is off.

## Brands and their system modes

- Extensions are separate assemblies found next to Dyna (`ExtensionList`, `IExtension`): ASUS (Armoury Crate modes), Lenovo, HP, Samsung; Windows'
  own power modes otherwise. Details and sources: [EXTENSIONS.md](EXTENSIONS.md).
- Lenovo gaming and HP need an administrator: helper service `DynaPower` (`Dyna.Power/Program.cs`, `Firmware.cs`, asked through `PowerHelper`).

## Setup, install, update, uninstall

- **Setup** (`SetupWindow`): checks what works on this PC (`PcCheck`), offers the brand's extension (and its helper), Snipper, the browser extension
  per browser, the power and sleep buttons, the phone, start with Windows, screen time and a desktop shortcut. Installs for the user only, without
  administrator rights, to `%LOCALAPPDATA%\Programs\Dyna` (`Installer`). Both helpers are installed with one question of Windows when both are
  wanted (`PowerSetup.InstallBoth`).
- **Opening a newer Dyna.exe** replaces the installed one and keeps the settings; the same or an older one only opens the settings.
- **Updates** (`Updater`, `GitHub`): every hour from GitHub's latest release, checked against GitHub's checksum, installed when nothing of Dyna is on
  screen and no full-screen app runs; not on metered connections (`Settings.AutoUpdate`).
- **Uninstall** (`Dyna.Unins`): from Windows' Installed apps; keeps settings, deletes screen time, removes browser registrations and asks to remove
  the helper services.
- **Snipper** (`SnipperSetup`): installed from its GitHub release and checked, 2.5.0 or newer.

## Settings window

Pages (`SettingsWindow`): General, Customisation (place, orientation, battery, sleep and its animations, status island design and order),
Screen time, Audio, Notifications (with calls and sensors), Phone, Bluetooth, Extensions (brands, browsers, Snipper), Updates. Closes when another
app is clicked (`ClickedAway`), Esc too. Cards and rows: `CardWindow`.

## Testing

- `dotnet run --project Dyna.Tests`: about 200 checks of logic without a screen (timings, parsing of call windows, notifications, sharing, LocalSend
  and OBEX against fake partners, animations begin as the picture and end black, the power button's actions, and so on). Each is listed in
  [CODEMAP.md](CODEMAP.md) under `Dyna.Tests/Program.cs`.
- What needs a screen, real apps or hardware was tried by hand and is noted in the sections above where it hasn't been.

## Not tried yet

- Telegram calls in the installed app: built from how its window was seen in a real call (Telegram 6, Qt 6.12), but not yet hidden and pressed
  live. A group call, WhatsApp versions other than 2.26.
- The setup's permission question for both helpers together, and the browser guides one after another, on a fresh PC.
- Brands other than ASUS on real hardware (Lenovo, HP and Samsung were built from other programs' sources).
- Several monitors with sleep animations and calls.
