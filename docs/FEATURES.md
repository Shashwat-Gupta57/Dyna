# Features

What every part of Dyna does, how it behaves, where its code is, and what hasn't been tried. Read this before changing a feature. Where a
place in the code is named, look it up in [CODEMAP.md](CODEMAP.md) for its file and line. Why things are built the way they are is in
[ARCHITECTURE.md](ARCHITECTURE.md); the brands are in [EXTENSIONS.md](EXTENSIONS.md).

[MINDMAP.md](MINDMAP.md) leads from each feature straight to its lines, and has the traps; it is for AI, not for people.

Keep this file true: a change to a feature changes its section here, in the same commit.

## Words

- **Island:** what Dyna shows at the edge. Each kind is a *status*, *audio*, *notification*, *charging*, *sensor*, *timer*, *share* or *call* island, and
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
  With `Settings.OverFullScreen` (off at first; suggested by Akrit P. Rawat) the edge opens them over films and pages in full screen, until the
  mouse leaves (`Visit`, `Desktop.LetsIslandsIn`): not over Direct3D games with the screen to themselves, and not while the mouse is hidden.

- **Temp:** .NET unpacks a few libraries of `Dyna.exe` into `%TEMP%\.net\Dyna`, into a new folder for each version. At its start Dyna deletes those of
  older versions, except where a copy still runs from them (`Installer.CleanTemp`).

## Theme

- Settings > Customisation > Theme (`Theme`, `Settings.Accent`, `Settings.IslandLook`): the accent (Dyna's green, Windows' own accent, blue,
  purple, pink, orange, red, teal) for switches, chosen buttons and what is in use; and the islands: black, graphite, see-through glass, a
  dark tint of the wallpaper's average colour (`Theme.Darkened`, from Windows' `TranscodedWallpaper`), or liquid glass. The styles look up `Accent`, `AccentFaint`,
  `IslandBack` and `IslandEdge` as they change (DynamicResource), so islands that are out change at once. No light mode yet: many views
  have their own light text.
- **One island** (`Settings.OneIsland`, off; Customisation > Place and layout > Islands at once): the time, music, notifications, calls and the rest are parts of one shape. It gets
  longer when something joins, and goes on in another line when the edge of the screen is reached (`Lines.Pack`, tested). Beside an open part, such as the controls,
  the small ones stand below each other. One spring moves the shape and its parts (`Lines`). The time is always first, and comes at the edge also while music
  plays. What is open stays open while the mouse is anywhere on it, and a song that slides under a resting mouse doesn't open. Always horizontal.
- **Size and length** (Settings > Customisation > Size and length): for each kind (`IslandKind`: status, audio, notifications, calls, timers,
  sensors, charging, sharing) a size from 50% to 500%, of all of it with its text and icons (`Settings.IslandSizes`, `Slot.Zoom`), and a length
  up to 500% of the sleek one (`Settings.IslandLengths`, `Slot.Length`), from 100%, audio from 50%. −, + or a typed number (`CardWindow.Percent`).
  In a longer island what is last moves to its end (`Spread`), but no island is stretched beyond its share of the row (`Slot.Share`). When
  all of them are still too large for the screen, they become smaller together. The length of notifications is the one on their own page.
- **Liquid glass** (`IslandLook.Liquid`), modelled on Apple's: what is behind an island is softened, bent at the rim with faint colours, livelier and
  lit from the top left, and darkened over bright pages so that white text stays readable (`LiquidLens`). It lies in a window of its own under the islands
  (`LiquidGlass`), looks at the screen about 40 times a second while something changes behind it and 6 times a second otherwise, and keeps nothing.
  In screenshots the islands are only see-through, without the bending.

## Status island

- **Sleek:** time, Wi-Fi with its strength, battery with percent. Green while charging, orange with energy saver, red at 20% and below.
  `StatusView`, `StatusIcons` (also used small inside the audio island), `Status` reads the values (`Status.Read`, `Status.Watch`).
- **Opening:** the mouse rests against the chosen place at the edge (`Place.IsAsked`, `EdgeTrigger`): seen there at two looks in a row
  (every 60 ms, 50 ms of rest), so it opens 60 to 120 ms after the mouse arrives, and passing doesn't open it. Not while a button is held, so dragging windows to
  the edge still works. While an audio island is there, the edge doesn't open the status island unless `Settings.StatusWithAudio`.
- **Announcing**, 4 s: charger connected or disconnected, battery falls to 20% (and 10% without `Settings.BatteryAlerts`, or both islands would say it), Wi-Fi lost for more than a short moment or back
  (`Announcer`).
- **Always on the screen** (`Settings.PinStatus`) and **on the empty desktop** (`Settings.StatusOnDesktop`, both off; Customisation > Status island): kept
  out by `App.Tick` (`keeps`), except over games, films and presentations. The desktop is empty when no window with a place on the taskbar is seen on that
  monitor (`Desktop.IsBare`, twice a second, 0.1 ms); overlays that let the mouse through, the Start menu and Alt+Tab don't count. While nothing
  else is out (`kept`): the edge of another monitor brings it there, an update installs, and it takes little: a new time each minute, battery and
  Wi-Fi every 10 s (`RefreshNowAndThen`), as reading them takes 20 ms. Timers, which come at the edge, come with the mouse on it.
- **With the Windows key** (`Settings.StatusWithStart`, on): while the Start menu or its search is in front (`Desktop.StartMenu`, so not for shortcuts such as Win+E,
  but also for the Start button), and 0.4 s longer. Beside an audio island that is out, whatever `Settings.StatusWithAudio` says; that one stays as it is. On the monitor of
  the menu, unless islands are out on another. Not over games and films. Windows draws the Start menu above all other programs, so at the bottom, centre it hides the island.
- **Every so often**, 4 s: every 15 min, 30 min, 1 h or a custom number of minutes (`Settings.GlanceMinutes`, 0 = off; set in the setup,
  where it starts at 15, and in Settings > Customisation > Status island). Only when no island is out and no game or film runs; the count starts
  over whenever an island is out (`Glance`).
- **Expanded** (`ControlPanel`): click the sleek one. Brightness and volume sliders (`Level`), system modes (`ModeGlyph`, from the brand's
  extension or Windows), Wi-Fi, Bluetooth, airplane mode, and in the top row phone (recent calls), bell (recent notifications), snowflake (hibernate, with the animation first, only if `Controls.CanHibernate`)
  and moon (sleep) side by side again since 4.10 (a click or key during the animation brings the PC back), and gear (settings). 380 px wide
  (slim 330), for four keys: Wi-Fi, Bluetooth, airplane mode and **Focus** (`Settings.Focus`, also in Settings > Notifications): while on,
  a notification is only a bell for 1.5 s (`NoticeView` bubble; a click opens all of it), audio islands are only their bars
  (`AudioView.SleekFor`, `SetOpenness`), the sensor island only its signs (`SensorView.Sleek`). Three designs (`PanelLook`: Lines, Dials, Slim); parts can be reordered and hidden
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
- **Expanded** when the mouse rests on it: title, artist, timeline (click to jump), previous, play or pause, next, loop, hide, and the time (small,
  `SmallClock`) with the status icons, which open the expanded status island in its place. One spring moves size, cover and bars together (`AudioView.SetOpenness`).
- **Something new** stays sleek (`Settings.ExpandNewAudio` off); on, it expands for a few seconds (`AudioSources.Introduce`).
- **Without an island** (`AudioFrom`, `Settings.AudioOff`; suggested by Ishaan D. Upadhyay): a switch for each well-known website and app, and for whatever
  plays while the settings are open. YouTube and YouTube Music are two; Spotify's app and website are one. The website comes from the extension
  (`site`, since 1.13), so without it only the whole browser can be switched off. Dropped in `Player.Read`, after `BrowserTabs.Covers`. Websites that
  play are not written down, as that would be a history; only those switched off are.
- **Only when its window is out of sight** (`Settings.OnlyUnseenAudio`, off at first; suggested by Akrit P. Rawat): `OnScreen` looks every half second
  which part of the player's window is on a monitor and under no other window. From 30% on it is seen, below 20% no longer. Minimised, in the
  notification area and on another virtual desktop is not seen. A browser tab is seen only when the window has its title, or in picture in picture
  (`page` and `floats` from the extension since 1.12; without it, the name of the song has to be in the title). `AudioSources.Look` waits for 2 or 3
  equal looks, keeps an island that is under the mouse, and one that was asked for from the status island. What can't be told has its island.
- **Short videos** (YouTube Shorts, all of Instagram and TikTok, Facebook Reels) get no island unless `Settings.ShortVideos`. `page.js` knows them by
  the page's address (`isShort`) and `BrowserTabs.Wanted` drops them, after `Covers` has dropped what Windows tells of the same browser. Without the
  extension they can't be told apart.
- **Leaving:** 8 s after pausing (`Presence`), a gap between songs is bridged. The arrow hides one until it stops (`AudioSources.Hide`).
- **Sources** (`Player` in `Media.cs`): Windows' media sessions; names are also read twice a second because Chrome signals new songs late
  (`Player.Look`). While an app closes, Windows may answer with nothing: `Player.Read` leaves that app out. VLC tells Windows nothing, so its window title, its audio session and media keys are used (`Vlc`): no position, no loop.
- **Font** (`IslandFont`, Settings > Customisation > Font, `Settings.Font`; suggested by Ishaan D. Upadhyay): a few of Windows' fonts as pictures, all installed ones with a search, and
  files of the user's own (`Settings.Fonts`, copied to `%LOCALAPPDATA%\Dyna\fonts`, so the file may be deleted). Only the islands change, not the
  settings, and never the icons. A font that is gone gives way to Dyna's own.
- **Bars** (`Bars`, `Settings.Bars`, chosen in the setup and under Audio with moving pictures, `BarsDemo`; suggested by Ishaan D. Upadhyay): **Beat**, the start, gives each of the six
  its own part of the sound, from the kick of a drum to cymbals (`Hearing`, `Spectrum`); **Volume** has all of them follow the loudness of the whole
  PC, each in its own random way (`Loudness`). That is also what comes until something is heard, and where it can't be.
- Long titles scroll (`Marquee`) and
  fade out at the ends by an opacity mask, never by painting over them: that would show on every look that isn't black.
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
- `calls.js` (1.8.1) runs only on web.whatsapp.com. It finds a call by its buttons (`callIn`): ringing = Accept + Decline (in a
  `role=toolbar`, card `voip-container-audio-call`), talking = a hang-up button; mute = `data-testid=mic-mute`; camera and sharing by their words;
  name (`voip-call-participant-info-name`), status (`voip-call-participant-info-call-state-text`, holding `voip-call-timer` or words) and picture
  (`[data-testid^=voip-container] img`), camera `camera-turn-on`/`camera-turn-off`, video `voip-container-video-call` (seen 2026-12-22), with words
  as a fallback. It tells Dyna as `webcall`
  (and `webcallphoto`) and presses the button Dyna asks for (`calldo`: accept, decline, end, mute, camera, share; show brings the tab forward).
  English words only for now. Dyna keeps these calls in `WebCalls` (an `ICalls`, next to the two `CallWindows`); while one is there, the
  browser's own notification of it is dropped, and a browser's incoming-call notification never gets Windows' box. A video call rings as one; while it goes
  on, the extension draws the largest playing `<video>` that isn't one's own
  (`isOwn`: mirrored, or a track with a device id and a label in words, as a camera has; a call's track has an id as label) into a 480 px JPEG about 12 times a second (`film`, `webcallframe`), and
  the island shows them in place of the live picture (`WebFilm`, `Call.Film`), only in memory; without pictures for 3 s it is a voice call again.
  WhatsApp Web has no screen sharing in its calls, so the island leaves that button out (`Call.CanShare`). A face is kept for the next call of the same person (`WebCalls.faces`), as its address doesn't change then. The photo is sent again when its
  address comes later than the call. **Calling back** (`WebCalls.Dial`, `webdial`): the extension types the name into
  WhatsApp Web's search, opens the chat whose title is exactly that name, presses its Voice call (and the menu item, if one comes), and clears the
  search; with no WhatsApp tab it opens one in the background first, and with no browser
  that has the extension running, Dyna opens `web.whatsapp.com/#dyna-call=<name>` in the default browser and the extension there calls. The
  extension keeps its connection to Dyna while a WhatsApp Web tab is open. If a step fails, the tab comes to the front. Steps go to the notes without the name. It also notes how the call parts are built: each shown button whose label
  has a call word, with six levels of what it sits in (tags, roles, data attributes), dialogs and videos, also in the Document Picture-in-Picture window
  WhatsApp moves a call into when another tab is chosen (watched from the page: extension scripts don't run there); at most once a second, when it changed.
  Words outside a fixed list of call words (such as names) become …. (WhatsApp Web has no `data-icon`s any more, seen on 2026-12-22.) `background.js` passes it on as `callnotes`, which `CallWindows.NoteWeb` appends to calls.txt if call notes are on (a full file is moved to calls.old.txt, `AppendNotes`). It is the first
  step to calls through WhatsApp Web, whose page the desktop app keeps closed to other programs.
- Dyna writes the extension's files and the native messaging registration at every start (`BrowserSetup.Register`); browsers take new files at
  their next start, or when the extension is reloaded. So the extension tells its version when it connects (`browser` in `background.js`; those before 1.9.1
  tell none), and if that is older than the one in the folder (`BrowserSetup.IsOld`, `BrowserTabs.Checked`), Dyna shows how to reload it
  (`App.RemindToReload`, `BrowserWindow` with `reload`): once per browser until Dyna starts again, not over games, films and calls, and it notices when it
  is done. **Every change in `Dyna.Browser` needs a new version in `manifest.json`**, or nobody is told.
- Adding it is left to the user (browsers allow no setup to do it): the guide `BrowserWindow` opens the extensions page, says to switch on developer
  mode and to drag the folder in. It notices when the extension connects (`BrowserTabs.Found`).
- The setup has one switch per browser of the Chromium family; afterwards the guides come one after another (`App.GuideThrough`,
  `Settings.BrowsersWanted`). The settings page Extensions lists every browser with Add / Added.
- Firefox and Zen take only signed extensions; the code works there but it isn't signed yet. Manifest version: `Dyna.Browser/manifest.json`.

## Stanex

- `StanexSetup`: downloads `Stanex.exe` from its GitHub releases (`GitHub.Latest("Stanex")`) and runs it with `--quiet-install` (it installs
  itself for the user, with a Task Scheduler task and an Apps entry). Offered in the setup (off unless chosen) and under Settings > Extensions
  (Install, or Try it, which closes the settings and runs `--try`; the installed version is shown). Removed in Windows' Apps.
- Its options in Settings > Extensions: the installed version with Check for updates (`StanexSetup.CheckNow`, with its progress in `Status`; the hourly one is the same), Keep Stanex up to date
  (`Settings.StanexAutoUpdate`, on by default), Black before the desktop (Stanex's shell mode, read from `HKCU\...\Winlogon\Shell`, changed with
  `--shell-on` / `--shell-off`: `StanexSetup.IsShell`, `SetShell`) and Try it.
- Kept up to date once an hour when that switch is on and the connection isn't metered: a newer release
  is downloaded and installed quietly over it (`StanexSetup.Update`, `InstalledVersion` from the exe). A playing Stanex is tried again the next hour.

## Notifications

- Dyna takes Windows' notifications (`Inbox`, `Notices.cs`) and shows them in a notification island (`NoticeView`); Windows' own box is made
  invisible while Dyna runs (`Settings.TakeNotifications`) and given back when it exits.
- Sleek length up to 500% and up to 3 lines, for all apps or per app (`NoticeSize`, `Settings.NoticeSizes`). Click to read all, again to put
  away, ✕ to remove it from Windows' list too. The app's logo does what a click on Windows' own notification does (`NoticeOpen`).
- **Mute:** an open notification has a bell with a line through it under ✕: notifications from that app with that title aren't shown again
  (`Settings.MutedNotices`, `MuteKey`, checked as they arrive). Listed with Unmute in Settings > Notifications > Muted notifications.
- Buttons of a notification can be pressed (`Inbox.Press`). One-time passwords are shown as "OTP is: 123456 from SENDER".
- Alarms, calls Dyna doesn't recognise (those Phone Link copies from the phone are left out altogether, `Inbox.IsCopiedCall`: the phone and the app on the PC ring by themselves), and notifications Windows keeps open until answered (after 35 s) keep Windows' box.
- Do not disturb and apps switched off in Windows work as before.
- **Bell** in the expanded status island: a notification island with Windows' list of notifications, newest first, up to 30 (`Inbox.Recent`,
  `RecentView`, `RecentItem`). Click one to open it as Windows would (`NoticeOpen.Open`), which also removes it from the list. It reads the list
  itself, so it works also when Windows shows no boxes. Stays 8 s, longer while the mouse is on it. The wheel glides, about two thirds of a row per notch (`SmoothScroll`).
- Dyna only takes a notification when Windows opens its box. If Windows' ShellExperienceHost hangs, no box opens and nothing shows: restarting
  that process (Windows starts it again) fixes it.

## Calls

- **Ringtone** (`Ringtone`, `Settings.Ringtone`; Settings > Notifications > Calls: Choose…, Try, App's own): any sound file plays over and over while a call
  rings in Dyna (WPF `MediaPlayer`: mp3, wav, m4a, aac, wma, flac). The calling app's own ring is muted meanwhile (its audio sessions, by
  `ICalls.AppProcess`) and given back as it stops ringing, so the call itself is heard; not a browser's, which also plays other tabs.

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
- **Back to the status island:** the large call island has a back arrow (`CallAct.Status`): the call becomes its slim line and the status
  island comes next to it.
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
  Calling back on WhatsApp goes through WhatsApp Web (`WebCalls.Dial`); for Telegram it only opens the app, because its main window isn't read yet. Contacts can't be searched yet.
- **WhatsApp Web in the background** (`WebWhatsApp`, `Settings.WhatsAppBackground`, off unless chosen): Dyna runs web.whatsapp.com in Edge
  WebView2 in a window far off the screen (not in the taskbar or Alt+Tab), with Chromium's background throttling and occlusion switched off so
  calls ring at once, and sound allowed without a click (`--autoplay-policy=no-user-gesture-required`): nobody clicks in that page, Dyna's Accept
  is a script's click, and a call stayed in Connecting without it. Signed in once with the QR code (the window comes up while WhatsApp asks for it), kept in `%LOCALAPPDATA%\Dyna\whatsapp`
  (deleted by the uninstaller). Microphone, camera and notifications are allowed only for web.whatsapp.com; its notifications come to the
  notification island as WhatsApp (what a click opens: below), with WhatsApp's sign, drawn when its app isn't installed (`LogoOf`). Dyna gives that permission itself, as WhatsApp asks for it only after a click on its own
  hint. WhatsApp's own switch for messages, which it puts off for good when it starts without the permission, is put on once (`TurnOn`). While
  WhatsApp Web is also open in a browser with the extension, Dyna's own is ended (`State.InBrowser`; `Tick`, `Next`), as both would ring; not during a
  call or while its window is shown. It starts again 20 s after the browser's is gone (`Patience`: a page loaded anew takes some seconds). The extension
  sends `webwhatsapp` with `open` (signed in, and the tab not put to sleep by the browser) and `notices` (the browser may notify and WhatsApp's own
  switch is on, `givesNotices`). Without `notices`, or from an extension before 1.10, Dyna's keeps running for the messages, silent except while talking
  (`IsInBrowser`). Messages come by `NotificationReceived`; those given to the service worker, as for calls, WebView2 would show in its own box at the bottom
  right, so `TakeNotices` sends them to Dyna. A call's is only shown if no call island comes within 2.5 s. A message that also comes
  from a browser or WhatsApp's app is shown once (`Copies`, 15 s). Links open in the default browser. It runs the extension's `calls.js`, which talks
  to Dyna through `dynaHost` (`chrome.webview`), so calls, video, calling back all work as with the extension (key `wv.` in `WebCalls`). The
  script reports `state`: loading, sign in (a large square canvas, the QR code) or ready (the search box). About 410 MB held in RAM when signed in (measured
  2026-12-24, before the following). Signed in, out of sight and without a call it rests (`Rests`, `Fit`): WebView2's low memory level, which on the
  sign-in page took it from 338 to 153 MB with its scripts running on at full speed; normal again for a call or when its window is shown. That level works
  only at the moment it is set, and mostly moves memory out of RAM; the page then filled up again (447 MB after 47 minutes). So every ten minutes
  `Tidy` collects its rubbish, which frees memory, and sets the level anew. Tried and left out: a smaller window (saves next to nothing) and
  blocking pictures while hidden (5 MB, and they stay missing afterwards). Its
  second page process is WhatsApp's service worker, not a spare one: neither `SpareRendererForSitePerProcess` nor a process limit removes it. Asked in the
  setup; those who update get the question once (`WhatsAppAsk`, `Settings.WhatsAppAsked`). Settings > WhatsApp shows its state, memory and
  processor, a switch and Show.
- **A click on a message of WhatsApp Web** (`WhatsAppLink`, `App.OpenNotice`; on its logo, or in the bell's list): one from a browser (`IsFromWeb`, by the page's address in Windows' notification) is
  clicked in Windows too, so the page opens the chat, and its tab and window come to the front (`webshow` to the extension, since 1.11). One of Dyna's own shows WhatsApp Web's tab in a browser,
  the default one first, or opens the page there. `Settings.WhatsAppBrowser` (automatic, a browser, or Dyna's window) and `WhatsAppPage`, any web page, change that (`Decide`, tested). Without the
  extension, or with an older one, the page is opened in that browser.
- **Others:** only if they send a Windows notification of the scenario `incomingCall` (`CallWords.InNotification`).
- **Notes:** `Settings.CallNotes` writes the structure of call windows to `%LOCALAPPDATA%\Dyna\calls.txt` (names of parts, never who calls). That
  file is how new WhatsApp versions are fixed.
- Switch: `Settings.Calls`, in Notifications.

## Timer island

- The Clock app's focus session and timers in an island (`ClockTimers`, `Countdown`, `TimerView`, `TimerItem`; `Settings.ClockInDyna`, on;
  Settings > Notifications). Sleek: a ring that fills as time passes, the time left, and Focus or the timer's name (only ring and time in
  Focus). Click for the time large, when it ends, and Pause or Resume and End, which press the Clock app's own buttons
  (`TimerPlayPauseButton`, `TimerResetButton`, `FocusSessionPlayPauseButton`, then `ResetButton`: pausing turns Windows' focus off, and Reset
  ends the session). One that runs out says "Done" for a moment. Blue for focus, orange for timers.
- **When it shows:** for 4 s as one starts, when the mouse rests against the edge (also while music plays, when the status island
  doesn't come), and with the status island; it stays while the mouse is on it (`timerShown`). Expanded by a click, it closes like the
  others when the mouse has left (`timerOpenStay`). At its top right, as in the audio island, the time and the status icons:
  a click opens the expanded status island beside it, and the timer becomes sleek again (`TimerAct.Status`). The pin next to them keeps the sleek one on the screen
  (`Settings.PinTimer`), and closes the expanded one; again to unpin.
- Read once a second by UI Automation from the Clock app's window (only while it runs, as `Time.exe`): a timer's `TimerViewGrid` says
  "Edit timer, 5 min, Running, 4 minutes 58 seconds, Remaining Of, 5 minutes 0 seconds, 11:56 AM", a focus session's `TickTimer` "19 minutes
  59 seconds, Remaining Of, 20 minutes 0 seconds" with `TitleTextBlock` "Focus period (1 of 2)". English names only for now. Between
  reads it counts down by itself. Timers are remembered (`remembered`): the Clock app lists them only on its Timer page and not while
  minimised, so one goes on from memory until it runs out, the Clock app says Not Started again, or (paused) the Clock app closes. Windows says only whether a focus session runs (`FocusSessionManager.IsFocusActive`).
- The Clock app's small floating timer (Keep on top, or as a focus session starts) shows nothing to UI Automation and has no CoreWindow:
  while a Windows focus session runs it is hidden as call windows are (see-through, moved to -20 000; not -32 000, which is where minimised
  windows are) and given back when nothing runs any more, Dyna closes or the switch is off. The island then counts on from the last time it
  read the session, or up from its start if it never could, without buttons.
- A Windows focus session also turns on Dyna's Focus while it runs (`Settings.FocusNow`, `ClockTimers.WindowsFocus`).

## Sensor island

- When an app starts to use the microphone, camera or location, a slim line says so once (`SensorWatch`, `SensorView`, `SensorItem`). Read from
  Windows' consent store in the registry; nothing is opened.
- Click for details per app. Microphone: **Stop** mutes that app's audio session at once, and Windows remembers it until Allow
  (`Settings.Microphones`). Camera and location: **Block in Windows** opens the right settings page, **Close app** ends it.
- While something is in use, the status island has a small green icon for it. Newer Insider builds don't name the app for location: "An app".
- **RAM and battery** (`HeatWatch`, Settings > Notifications > Sensor alerts, both on at first): the sensor island at 75, 90, 95 and 100% of the memory used
  (`Settings.MemoryAlerts`, `Desktop.MemoryUsed`, rounded up), and at 50, 30 and 10% of the battery left (`Settings.BatteryAlerts`; not while charging, and not for a level it
  already was below when Dyna started). Looked at every 15 s, told at the second look; again only after falling 5% (battery: rising 3%), and at most every 10 min for each step.
- **CPU and fans** (`HeatWatch`, the same page): only where an extension can read them (`IHeat`, so far ASUS). The CPU at 75, 85 or
  95 °C (`Settings.HotCpu`, off at first; the chosen step and those above it), and a fan at the speed the user chose (`Settings.FanAlert`, 0 = off), asked in the
  setup and once of those who update (`FansAsk`, `Settings.FansAsked`). Looked at every 15 s and 5 s after something was near, as it takes two looks in a row
  (`StepLog`). The same is told again after 10 minutes at the earliest. During games and films it waits.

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
- **The share island** (`Sharing`, `ShareView`): places to drop on, then progress, then done or the problem with other ways to try. More can be
  dropped while something is being sent: every drop has its own line (`ShareRow`), the newest above the others, each with its own stop button.
  Phone Link sends them at the same time; with LocalSend and Bluetooth the next one waits for its turn.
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

## Opening apps

- `Settings.Opening` (off; Customisation > Opening apps): **Deblur** lets every app come out of a blur, only within its own edges; **Pull out** pulls it out of the edge of the screen like a cloth (`PullOut`, `Warp`). 650 ms at 100% of `Settings.OpeningSpeed` (25 to 300%). `Openings` is told by Windows
  (`SetWinEventHook`, shown and uncloaked) on a thread of its own, and lays `BlurStage` over the app: the place as it was, and above it a live picture (`Shot`)
  that fades in and gets sharp, or takes its way from the bottom. The app itself isn't touched.
- Pull out comes from one of the twelve places at the edge (`Settings.PullEdge`, `PullSpot`; bottom centre at first), in the middle of the thirds of that edge.
  With `PullRandom` from another one each time, never the same twice in a row, but not from those in `PullLeftOut` (`PullOut.Next`, `PullOut.ForRandom`). The
  settings only show them while Pull out is chosen (`SettingsWindow.PullPlaces`).
- Pull out: the app's place with 90 px for its shadow is covered by how it was. At the end that gives way within 90 ms, so the shadow comes softly.
- **Build** (`Building`, `BuildPlan`): 4 to 8 cursors drag the window and its panes out, type its writing, put in its icons, and one adds the shadow with a right-click, as in
  Stanex. `Parts.Read` finds panes, writing and icons in the picture alone, once it has stopped changing (`Parts.IsSettled`), at the latest after 1.5 s. The live picture is there from
  the start, under patches that are taken away. The plan takes at most 1.7 s, all of it 2.5 to 4 s.
- **Blueprint** (`Drafting`): a blue sheet with a grid, the same parts on it as plain bars, then the app square by square, and the lines get shorter until they are gone. About 2.3 s.
- **Dust** (`BlurStage.Dust`, `Warp.DrawDust`): up to 140,000 grains fly in, those at the chosen side first (`Settings.DustFrom`: left, right, top, bottom or random), 1.3 s.
- Build and Blueprint end with a click on the app, or when another program's window comes to the front that isn't opening itself.
- **Random** (`Openings.Next`): another one each time, never the same twice in a row, not from those in `Settings.OpeningLeftOut`. An app closes with the one it opened with
  (`Openings.Way`), also with the same random place or side.
- **Closing** (`Settings.Closing`, on; `Openings.Leave`): the same animation backwards when the app in front is closed or goes to the notification area. Build and Blueprint at twice
  the speed, Build without the right-click. Not for apps closed while others are in front, nor Store apps, which Windows only cloaks.
- The app isn't seen before its animation: the picture that covers it is taken at the click (`Openings.Glimpse`) and when its window is made (`Openings.Expect`), and waits on the graphics card (`BlurStage.Hang`); an app that closes is in that picture too, and all is done once at the start, unseen (`Openings.Rehearse`).
- Several at once, up to four, each with a stage of its own (`Openings.Prepare`); the newest is above. One that is covered by a newer one keeps its last picture.
- Counted as an app: a window with a title bar or frame, no owner, at least 200 x 120 (`IsApp`, `HasFrame`, `IsLarge`), seen in its middle (`IsSeen`) within 800 ms: browsers started anew come to the front about 50 ms after
  they are shown, and the Start menu covers the whole screen until it has gone. Until then the place is covered by how it was. Also one
  that comes back from the notification area; not one that comes back with another virtual desktop.
- **Minimising** (`Settings.Minimising`, on; `Openings.Minimised`): backwards when the app in front goes to the taskbar, forwards when one comes back, the way it
  went. Windows' own flight to the taskbar and back (0.2 s, `Flight`) is hidden by the curtain over the whole screen. Build and Blueprint at twice the
  speed. Not while the app is still opening.
- Moved within 250 ms, as many apps do: it starts anew at the new place. Later, or when closed: it ends. Not during games, films, presentations and the
  sleep animation, nor when Windows' own animations are off. After three failures of the graphics card it gives up until switched on again.
- Pictures stay in memory and are gone with the animation. A full HD one takes 18 ms on another thread (measured 2026-12-25).

## Sleep

- **Sleep from Dyna:** `Night.Begin(Controls.Sleep)`, from Windows' own Sleep (below), the buttons, or Try it in the settings. The snowflake runs
  `Night.Begin(Controls.Hibernate)`. Every monitor is captured into memory (never saved), covered by a
  window, and one way of darkening plays on it; then the PC sleeps. A key or click runs it backwards and the PC stays awake. At most 15 s after
  sleeping it closes by itself.
- **Real sleep:** PCs with only modern standby must not use `SetSuspendState` (Windows hibernates instead); they switch the screen off
  (`Controls.Sleep`, `Controls.HasOldSleep`).
- **While dark** nothing is drawn: the frame loop stops at darkness (`Darken`) and a timer looks four times a second whether the PC stayed awake
  (`Watch`: 15 s without sleep, or a key or the mouse 2.5 s after, brings the screen back fast). Before 4.8 it drew 60 times a second for up to
  15 s with the screen off, and Windows logged "Austerity Battery Drain Budget Exceeded" during such a standby (seen on 2026-12-22).
- **Waking up** (`Settings.WakeAnimation`, on; Customisation > Sleep): when the screen goes off (`PowerButton.ScreenChanged`, from
  GUID_CONSOLE_DISPLAY_STATE) the covers stay; after the lid or the timeout Dyna puts black ones up (`Night.ScreenOff`, `blackOnly`). When it comes on
  (`ScreenOn`), each cover takes a fresh picture of what is under it (covers are left out of screen pictures, `SetWindowDisplayAffinity`), and
  the animation it went with, also a random one, runs backwards at 1.4 times its speed (`Wake`, `Cover.Renew`). A locked PC waits for the sign-in. A key or the mouse after sleep
  also wakes it, should Windows not tell. Covers that were never shown, with the screen off, just go.
- **Stanex** (github.com/Shashwat-Gupta57/Stanex, its own app): after a power-on your desktop builds itself. When the screen comes on and
  Windows started anew meanwhile (Kernel-Boot event 27 newer than the screen going off: waking from hibernation), Dyna's wake animation steps
  aside for it (`StanexSetup.StartedSince`), but its black covers stay until Stanex's own black is up (`HandOver`, the event
  `Local\Stanex.Covering`, `StanexSetup.IsCovering`; at most 8 s), and Dyna starts it at once (`StanexSetup.Start`; its task comes 3 s later), so the desktop isn't seen before Stanex builds it. With Stanex
  installed, the black covers go up whenever the screen goes off, also with the wake animation off.
- **Eleven ways**, each an `IFading` whose picture depends only on the time (so it can run backwards): Letters (`Nightfall`), Dust (`Dust`),
  Blur (`Blurring`), Ripple (`Ripple`), Flash (`DarkFlash`), Shred (`Shredding`), Zip (`Zipping`), Fall (`Falling`), Close (`Closing`), Decay
  (`Decaying`), Disco (`Disco`). Made by `Fading.Make`. **Random** picks one each time, never the same twice in a row, from those not left out
  (`Fading.Next`, `Settings.SleepLeftOut`). Previews in the settings run the same code small (`FadingPreview`).
- **Closing the lid during the animation** (`Lid`, `Night.Hurry`, `PowerButton.LidMoved`): before Shut down and Hibernate, closing the lid is set to do nothing in Windows'
  active power plan (no administrator needed), so Windows doesn't begin to sleep. Then the rest of the animation is skipped and the PC goes off at once. 5.9.4 only did the latter,
  and lost the race against Windows' sleep. What the lid did is written to `%LOCALAPPDATA%\Dyna\lid.txt` first and given back when it is over, on waking, or at Dyna's next start
  (without autostart by `--lid` in RunOnce). A PC still on 30 s after the lid closed gets it back and sleeps (`Lid.Late`). Times and Windows' answers are in `power.txt` next to it.
- **Esc** during these animations, also on waking up, shows the screen at once, and the PC stays on (`Night.Quit`). It is a hot key while the animation runs (`TakeEscape`), as another
  program may have the keyboard. Too late once the PC is really going. Any other key or a click plays the animation backwards.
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
- **The download** (`Dyna.Setup`, 84 MB) unpacks Dyna and its .NET to `%LOCALAPPDATA%\Dyna\update\<version>` and starts it from there; Dyna then sets
  up, updates, or runs without being installed. Opening it again repairs an installed copy whose .NET lost files (`Installer.IsWhole`).
- **Updates** (`Updater`, `GitHub`): the small file (10 MB, `Installer.SmallUpdate`) when the installed .NET fits, otherwise or when that fails the
  complete `Dyna.exe`. Any version can be skipped: see "Updates and old versions" in ARCHITECTURE. Every hour from GitHub's latest release, checked against GitHub's checksum, installed when nothing of Dyna is on
  screen and no full-screen app runs; not on metered connections (`Settings.AutoUpdate`).
- **Settings from another version** (`Settings.Read`): a choice this version doesn't know costs only itself; all others stay.
- **Uninstall** (`Dyna.Unins`): from Windows' Installed apps; keeps settings, deletes screen time, removes browser registrations and asks to remove
  the helper services.
- **Snipper** (`SnipperSetup`): installed from its GitHub release and checked, 2.5.0 or newer.

## Settings window

Pages (`SettingsWindow`): General, Customisation (a list that opens pages of its own, `SettingsWindow.Parts`: Place and layout, Theme, Size and length, Status island with its battery, design and order, Opening apps, Sleep; the arrow by the title or the tab leads back),
Screen time, Audio, Notifications (with Focus, timers, muted ones, calls, the ringtone and sensors), Phone, Bluetooth, WhatsApp, Extensions (brands,
browsers, Snipper, Stanex), Performance, Updates. Closes when another
app is clicked (`ClickedAway`), Esc too. Cards and rows: `CardWindow`.

## Performance

- Settings > Performance shows, once a second while the page is open, the memory (held in RAM for itself, `Desktop.MemoryOf`, as Task Manager; not private bytes, which count what is only reserved) and processor share of Dyna, of DynaLink (one
  per browser with the extension), of WhatsApp in the background (its WebView2 browser and all it started, `Desktop.UsageOfTree`), and together
  (`Meter`). The processor share is of all cores, since the last reading.

## Testing

- `dotnet run --project Dyna.Tests`: about 200 checks of logic without a screen (timings, parsing of call windows, notifications, sharing, LocalSend
  and OBEX against fake partners, animations begin as the picture and end black, the power button's actions, and so on). Each says what it
  checks. `Dyna.Tests.exe clock`, run directly with the Clock app open, tries the timer island's reading and buttons on the real app: it starts a
  timer and focus sessions, and ends them.
- What needs a screen, real apps or hardware was tried by hand and is noted in the sections above where it hasn't been.

## Not tried yet

- Telegram calls in the installed app: built from how its window was seen in a real call (Telegram 6, Qt 6.12), but not yet hidden and pressed
  live. A group call, WhatsApp versions other than 2.26.
- The setup's permission question for both helpers together, and the browser guides one after another, on a fresh PC.
- Brands other than ASUS on real hardware (Lenovo, HP and Samsung were built from other programs' sources).
- Several monitors with sleep animations and calls.
