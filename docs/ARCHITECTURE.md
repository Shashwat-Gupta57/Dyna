# Architecture

Why Dyna is built the way it is. What each feature does, in detail: [FEATURES.md](FEATURES.md); where each class and function is: [CODEMAP.md](CODEMAP.md). For working on it with an AI there is also [MINDMAP.md](MINDMAP.md), which isn't written for people.

C# on .NET 10 with WPF. Three packages: NAudio.Wasapi for the loudness, VLC, the microphone and the ringtone; WebView2 for WhatsApp in the background; EventLog for telling a power-on from waking up. The motion is Snipper's, with the same values. The colours are those of Dyna's icon: black, white and one green, unless another theme is chosen (`Theme`). Others only where they say something: system modes, a low battery, energy saver.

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
- It does not open over full-screen apps, games or presentations, unless `OverFullScreen` is on and the mouse rests at the edge (`Visit`). Even then not over a game with the screen to itself (`SHQueryUserNotificationState` 3): a window above it can minimise it. Notifications do, when Windows shows them there.
- `App.Tick` makes a list of the islands that should be there (`IslandItem`) about 16 times a second, and `IslandWindow.Show` brings them in, changes them or takes them away. Each has a `Slot` in one row of one window as wide as the screen, or in a column at the left and right edge, so they move aside for each other. Sleek audio islands lose their title and then their bars when there are many. A notification waits only when there is no room.
- `Place` is the edge and the part of it that was chosen: where the mouse opens the island, the corners that stay free, and which way it comes and goes. Another place closes the window, and the next one opens there. Between two monitors there is no edge to push against, so there it is hard to open.
- The expanded status island opens in place of the island it was asked from.

## Names

The states are called islands: the **status**, **audio** and **notification** island, each **sleek** or **expanded**, and the **charging** island, which is only sleek. The expanded status island is `ControlPanel` in the code.

## Music

- Every app that plays has its own audio island, in the order they came (`AudioSources`). Only one is expanded at a time.
- A browser reports only one of its tabs to Windows, so without the extension two tabs of one browser are one audio island.
- Finding the window of what plays (`OnScreen`): a media session only has the app user model ID. Windows give that ID for Store apps and browsers (`SHGetPropertyStoreForWindow`, `GetApplicationUserModelId`), other programs only as the name of their file, and those made with Electron often set one nobody can ask for, so the program's name is looked for in it.
- Every answer of a media session may be null, not only an error: while an app closes, mostly after the PC wakes up. Unchecked, this crashed Dyna up to 5.9.6.
- After a crash Dyna starts itself again (`App.StartAgain`), but only if it had run for a minute, so it can't crash in a loop. Windows' own `RegisterApplicationRestart` was tried on 2027-01-02 and started nothing. Crashes inside Windows' own code, outside .NET, are not caught.
- VLC must get its commands sent, not posted: 3.0.24 crashes on a posted `WM_APPCOMMAND`.

### Browser extension

`page.js` (in the page) -> `relay.js` -> `background.js` -> `DynaLink.exe` (started by the browser, native messaging) -> pipe `Dyna.Media.<session>` -> `BrowserTabs.cs`, and the same way back for the controls.

- While a browser's extension reports tabs, what Windows says about that browser is dropped. A song that was first heard of through Windows keeps its island (`AudioSources.Report`).
- `page.js` reports straight from the events of the player. Timers run only once a second in tabs that are not seen.
- Covers are loaded and drawn anew as small JPEGs by the extension, so no file of a website reaches Dyna.
- `Browsers` finds them in Windows' own list (`Clients\StartMenuInternet`), in which every browser enters itself, and tells the family by the files of the engine: `xul.dll` for Firefox, `*_elf.dll` for Chromium. No name is needed, so new ones are found too.
- Browsers accept extensions from other programs only out of their stores, and then still ask. Policies would force one in, but only on managed PCs. They don't open their extensions page for other programs either. So the extension is loaded unpacked from `Programs\Dyna\Browser`, by the user. Its id follows from `key` in `manifest.json`. In a store it may get another id, which then has to be added to `allowed_origins` in `BrowserSetup`.
- Firefox and its relatives take only extensions signed by Mozilla. The same files work there, as `dyna@shashwat-gupta57.github.io`, and Dyna already tells them where its program is.
- `BrowserTabs` looks up which browser started the `DynaLink` at the other end of the pipe. `DynaLink` doesn't tell it itself, because a browser keeps running an old one after an update. That is how the settings know where the extension has been added, and which entry of Windows to drop; where that name isn't known, the entry with the same title is dropped.
- An update of Dyna replaces these files; browsers take the new ones at their next start or when the user reloads the extension. Dyna can't do that from outside, so it compares the version the extension tells with the one in the folder and shows how.

- Apps report what they play to Windows (`GlobalSystemMediaTransportControlsSessionManager`), and Dyna sends the controls back the same way. For a browser this is the title the page gives, not the tab.
- Chrome signals a new song up to 20 seconds late, or never (measured 2026-12-20), while Windows already has its name. So the names are also read twice a second, which takes about 1 ms.
- VLC 3 reports nothing. Its window title, its sound session and the media keys are used instead, so there is no position.
- Looping: the extension sets `loop` of the player in the page, and apps that offer repeating to Windows are asked for it. For all others that can jump to a position, Dyna jumps to the start up to 0.6 s before the end (`AudioSources.Rewind`), because at the end most of them already go on to the next one. Pages such as YouTube Shorts repeat by themselves without using `loop`, so there the button is off and can't stop it. VLC tells neither its position nor whether it repeats, so it has no loop button.
- Other apps that only make sound are not shown.
- The islands' font is a resource (`IslandFont`, `IslandDigits`), so never write a font's name into an island. A chosen one is wrapped in a composite `FontFamily`: the line height and baseline of Segoe UI Variable, a scale that makes its small letters as tall and its lines at most a tenth longer, and Segoe UI behind it for what it can't write. Without that, fonts with tall lines push the text out of the sleek islands. WPF gives another font for one that doesn't exist, without saying so: `IslandFont.Find` compares the name or the file. It keeps added files open, so a removed one is deleted at the next start (`Clean`).
- The bars (`Hearing`) take what goes to the speakers (WASAPI loopback of the default output, everything mixed, also with several audio islands), and a Fourier transform over 43 ms splits it into six parts. Each part is measured against its own loudest of the last seconds and its usual level, so a hit stands out from a bass line, and quiet music moves them as much as loud music. Bluetooth is heard about 0.15 s later than it is played, so for outputs whose bus begins with `BTH` they wait as long; that number is a guess, headphones differ. Listening stops 3 s after the last bars moved. Measured 2027-01-02: about 1% of one core, 0.025 ms for a look.
- One spring (`Openness` in `AudioView`) moves the size, the cover and the bars together.

- A long title is drawn once as a picture and moved with the screen's refresh (`Pulse`), at most 60 times a second.

### Mute button

`MutePause` looks at the speaker 16 times a second. Muting with the same volume is the button; with another volume, or with the volume up key, it isn't. What it paused goes on only if it is still paused then.

## Timers of the Clock app

- Windows tells only whether a focus session runs (`FocusSessionManager`), not how long; starting and ending one needs a permission from Microsoft. So `ClockTimers` reads the Clock app's window once a second with UI Automation and presses its buttons.
- Its small floating timer can't be read at all, and the full window lists timers only on its Timer page and not while minimised. So Dyna remembers what it read last and counts on.
- The floating timer has nothing that names it. It is taken for the small frame without a title, only while a focus session and the Clock app run; it is given back when they end.
- A window that is hidden goes to -20 000, not -32 000: there Windows keeps minimised ones.

## Theme

The styles look the accent and the islands' colours up while they run (`DynamicResource`). A `StaticResource` brush is frozen with the first use of its style and could never change. There is no light mode yet: many views have their own light text.

### One island

With `Settings.OneIsland` the window has one `Island` (its shape, its movement over the edge, its glass) around a `Lines` panel, and every `Slot` in it is only a part, without a shape of its own. Everything else, the views, their clicks and `IslandWindow.Fill`, is the same for both. `Lines` works out the places for the sizes the parts are going to have (`Slot.Final`), not those they have in the middle of a movement, or a part would jump to the next line while its neighbour is still growing. Then each place, and the size of the shape, is a spring of its own that can turn back at any moment.

### Size and length

An island is made larger by a `LayoutTransform` on its `Slot`, so text stays sharp and no view knows about it. What is drawn as a picture (`Marquee`, the glass) asks for `Slot.Zoom`. The window grows only for the largest kind it has shown, not for all in the settings: software drawing of a large transparent window takes more of the processor. A `Viewbox` round the row makes everything smaller together when it is too much for the screen. Stretching stops at an island's share of the row before that, or a long island would be made small again to fit.

### Liquid glass

Two windows. The islands' own has only a light tint and stays in pictures of the screen, so Snipper can capture it. Right below it is `LiquidGlass`, which is left out of them (`SetWindowDisplayAffinity`), or it would see itself. It takes a picture of the screen with `BitBlt`. The islands' text is in that, but Dyna knows what they drew and takes it off again; where text covers too much, the pixels around it fill in. `LiquidLens` then does the optics on the processor.

- The rim bends light as glass of 1.5 with a rounded edge does; blue is bent a little more than red.
- WPF draws all the time once somebody asks for its frames, so it is asked only while something moves, and a timer looks 6 times a second otherwise.
- Measured 2026-12-24, in percent of one core, against the black look: 2 more with only the time out, up to 6 more with an audio island and its bars.
- Didn't work: Windows' Magnification API gives a black picture here. `HostBackdropBrush` gives only its own strong blur, never the picture, so nothing can be bent.

## Opening apps

The blur runs in Windows' compositor (`Windows.UI.Composition`), not in WPF: Dyna draws in software, and while an app starts the processor is busy. The compositor needs the blur described through `IGraphicsEffectD2D1Interop`, which only Win2D has ready made; `Blur` does it in a few lines instead of that package. Numbers in it must be boxed by Windows' own `PropertyValue`, .NET's boxes are refused.

- Other programs' windows can't be blurred or hidden without changing them, and one left hidden by a crash would be lost. So a window above shows a picture of the same place, taken with `BitBlt`, about every 30 ms. It is left out of pictures of the screen, or it would see itself; so it isn't in the user's own screenshots either.
- That window has to be there before the app is seen, and the first picture is what takes long: 25 to 60 ms, everything else 5 to 10. Windows tells of a window when it is made, mostly long before it is shown, so `Openings.Expect` takes the picture then and every 200 ms until the app comes. 
- Even then Windows takes 50 to 90 ms to show a new cover, as its picture goes to the graphics card first (measured 2026-12-26), and fades the app in meanwhile: with 5.9.1 VS Code was seen for 24 to 390 ms, most on a busy PC. So a curtain hangs ready (`BlurStage.Hang`): the picture of the whole screen, on the card already, but cloaked. `Drop` uncovers the part where the app comes, which takes one frame, and it stays until the animation's own cover is really on the screen (`BlurStage.Shown`). Right after a click it is dropped before the app is shown at all.
- Closing: once an app has gone it can't be pictured. So a click or one of a few keys (`Openings.Keys`, asked 33 times a second; no hook, no other key) takes the picture ahead too (`Glimpse`).
- Minimising and bringing back: Windows tells of both as its own animation begins (events 0x16, 0x17), which can't be switched off for other programs. The window flies past its place to the taskbar for about 170 ms, so the curtain covers all of the screen but the taskbar until then, and only after that the app is pictured or taken away.
- It is drawn on the card the screen is connected to (`Card.Driving`). Windows gives programs the strong card of a laptop, which took 330 ms to get ready instead of 70, more when it sleeps.
- `tools` for this aren't kept: a program that opens VS Code over green and reads nine pixels of every frame Windows shows (desktop duplication, on the card of the screen, `Openings.IsSecret` off, `Shot.Only` against feedback).
- It lies above every normal window and below all that stays on top: taskbar, islands, Snipper.
- Pull out: the compositor can only move, turn and stretch whole pictures, so `Warp` draws with Direct3D itself, one call for each frame: 256 lines, whose places `PullOut.Lines` works out. Edges and corners are made smooth in the shader. It is worked out as if it always came from the bottom; for another edge the screen is turned (`PullOut.Turn`), and the shader turns it back. It draws into one of the compositor's surfaces, which shares a texture with others, so only its own part may be touched.
- The picture of how it was is taken once, of the whole monitor: many apps move just after they have shown up, and would be in a second one.
- An app that is started from the Start menu would have the menu in the picture of how it was. So that picture is taken when the menu is uncloaked, before it is drawn (`Openings.OnStart`), and kept until two seconds after it has gone.
- Closing: Windows tells of it when the window is already hidden, but fades it out; 18 and 29 ms after, a picture still shows all of it (measured 2026-12-25). Where it was is noted three times a second (`Openings.Watch`), as a closed window can't be asked.
- Dust is drawn in one call too: the shader works out each grain from its number, so nothing is sent to the graphics card but the time.
- Build and Blueprint are visuals of the compositor, moved every frame by one clock (`Scene.Move`). What the app consists of is read from its pixels: UI Automation is slow while an app starts, and makes browsers build their whole tree. The way of finding writing is that of Stanex; the panes are regions of one colour.
- A stage that covers the whole screen is taken for a game by Windows, and Dyna would hide its islands: the window property `NonRudeHWND` prevents it (checked 2026-12-25).
- Compositor and Direct3D device are shared by all stages (`BlurStage.Card`).
- One dispatcher queue per thread: making a second one fails, also after the first stage is gone.

## Sensor island

`SensorWatch` looks once a second on another thread, which takes about 2 ms. `SensorLog` decides what is news.

- **Microphone:** the active recording sessions of Core Audio, with their process. Works on every Windows, also for desktop apps. Stopping mutes the session; measured 2026-12-20, the app then gets silence. Windows keeps that mute for the program, so the choice is kept in the settings (`Microphones`) and applied to every new session.
- **Camera:** `IMFSensorActivityMonitor` reports the processes that have one open.
- **Location:** Windows writes the last use of each app into `CapabilityAccessManager\ConsentStore\location` in the registry. With the per-app permissions for desktop apps (Insider builds from August 2026; seen on 26300.10251) it stopped doing that: the list is now in a database only administrators can read, and a `Deny` written to the registry changes nothing. What is left is the state `UsageChangeWnf`, a counter without a name. It is not documented.
- Windows has no interface for taking the camera or the location from one app, so the island opens its settings or closes the app.
- Pages inside apps run in `msedgewebview2.exe`; the app that started it is named instead.

## Screen time

Names, times and places of windows only. No screenshots and no recording of the screen, ever.

`ScreenTime` looks once a second, and `Journal` writes a line only when something has changed, into one text file per day. `DayUse.Add` reads it and adds it up. So what was open and in front at any moment can be told later too.

```
01:03:12	open	Google Chrome	C:\…\chrome.exe
01:03:12	front	Google Chrome	YouTube
02:11:00	battery	64
02:14:30	away
02:20:11	======shutdown======
```

```
01:03:12	screens	0,0,1920,1080
01:03:12	window	4	Google Chrome	0,0,960,1040
01:03:12	order	4 2
01:10:40	hide	2
```

- Since 2.7, the windows too: `window` is the number, the app and the place (left, top, width, height in pixels, without the shadow), written when one opens, has been moved or comes back; `hide` when it is minimised or on another virtual desktop; `gone`; `order` from the front to the back. `front` has the number of the window at its end. A window that is dragged is written when it has stood for a second.
- `DeskHistory` plays these lines up to any second and gives a `DeskState`; `DeskView` draws it, `LaneView` is the timeline, both in `TimeMachineWindow`. Where nothing is known, such as before 2.7, it says so.
- Every line goes on until the next one. After a line with `======` all apps count as closed; what is open is written again after the start.
- Marks that begin: `startup`, `Dyna started`, `awake`, `new day`. All others end: `shutdown`, `signed out`, `sleep`, `midnight`, `Dyna closed` and so on.
- Once a minute only the time of the file is changed. If the power fails, the next start adds the missing end at that time.
- A new title of the same window counts when it has stood for 3 seconds, or titles with a clock would fill the file.
- Only the tab in front is known, not those behind it.

- Steps of more than 10 seconds are sleep.
- A title names the tab. Private windows of browsers are told by what follows the name of the browser, because the word itself is translated; anything unusual there counts as private.
- `Drain` shares out every loss of the battery among the apps that were in front since the last percent. That is measured, but it includes what apps in the background use. Windows' own numbers for each app are only for administrators.
- `SystemExecutionState` tells films, where nobody touches anything, from an empty chair.

## Calls

WhatsApp and Telegram have no interface for calls.

- `CallWindows` is told by Windows (`SetWinEventHook`, only for WhatsApp's process) when WhatsApp shows a window, hides it at once, and looks at its parts with UI Automation. WhatsApp 2.26 is a WinUI 3 app, where the names of parts in the program are their automation ids: `ConvoName`, `CallType`, `NewEndCallButton`, `NewMicMuteButton` and so on. The buttons to answer have no name of their own, so they are told by `AcceptCallButtonText` inside, or by their words (`CallLayout.Read`); the one to decline comes right after the one to answer.
- A window stays hidden only while the buttons that are needed are known. Otherwise it comes back, after at most 1.5 seconds, and also when a press fails or Dyna ends. Hidden means see-through and off the screen, because UI Automation must still work. See-through alone let Windows' opening animation show it for about 150 ms.
- When another window is clicked, WhatsApp makes its call window small, without the button to hang up. So Dyna keeps it large, and if a button is missing, it gives the hidden window the focus until the button is there, and then gives it back.
- Whether the microphone or camera is on is only told by the words on their buttons, or in other languages by their having changed since the call began.
- A video is a live thumbnail of the window manager (`LivePicture`), from the hidden window. The graphics card draws it above everything else in the island, so its buttons are beside it and not on it.
- WhatsApp can accept a press on "End call" and do nothing, when it is just making its window small (seen on 2026-12-21). So after hanging up or declining, Dyna looks whether the call is over (`CallLayout.IsEnd`, or the window is gone), presses again up to three times, and shows WhatsApp's window if that doesn't help. The window that says the call has ended stays hidden, and is closed if Dyna hung up.
- A click on the large picture is turned into a place in WhatsApp's window, and the button there is pressed with UI Automation (`CallWindows.PressAt`). So everything WhatsApp puts on the video works in the island: questions, stopping to share, its other buttons. When a question comes (`Asks`), the island opens by itself; without a video, WhatsApp's window is shown.
- WhatsApp's share button counts as switched on already while one chooses what to share. Sharing has begun only when there is a `StopSharingButton`.
- While it rings, WhatsApp may write "Unknown number" for somebody it knows, and has the right name once they talk. So the name in the window at the moment counts, and the one that rang only where there is none.
- While it is hidden, the window is also taken out of the taskbar (`ITaskbarList`) and Alt+Tab (tool window).
- The picture of who calls is only in WhatsApp's window. `PrintWindow` draws that window in memory, `AvatarPicture` is cut out, and nothing is saved.
- Apps can tell Windows about a call with a notification of the scenario `incomingCall`. Its buttons are pressed in Windows' hidden box (`Inbox.Answer`).
- The ringtone is played by Dyna; the app's own ring is muted through its audio sessions, as the microphone is. Not a browser's: that would mute every tab.
- `CallNotes` in the settings writes how call windows are built to `%LOCALAPPDATA%\Dyna\calls.txt`, without who is calling.

## Going to sleep

`Night` takes a picture of each monitor, covers it with a window that shows the same, and lets one of eleven ways draw on it (`IFading`, made by `Fading.Make`). The picture stays in memory.

- `Nightfall` has seven series of letters, half a second apart. A letter takes only its own shape out of the picture. Each series is shifted and a little bolder, and the letters of the last one grow until they touch, or gaps would stay.
- `Nightfall.Draw` depends only on the time, so a key or click just lets the time run backwards. Only parts that change are written.
- `Dust` cuts the picture into grains of two pixels at 100%. When each one leaves, for how long and where to is worked out once; noise makes the edge uneven and lets neighbours fly in streams. Each picture is drawn anew: first what still rests, mixed with a blurred copy just before it dissolves, then the grains in the air.
- `Blurring` goes through four copies that are blurred more and more, `Ripple` bends the picture around a circle that grows, and `DarkFlash` takes light away around one point, then everywhere, and ends with a faint negative. In `Movings.cs` the picture is a thing that is moved: for each pixel of the screen they work out which one of the picture is there. In `Spreadings.cs` it is worked out once when each place is gone: blocks catch it from their neighbours, or the first spot of the mirror ball gets there. `Fading.Next` picks for Random; the settings keep those that were left out, so new ones take part by themselves. To add a way, implement `IFading`: the time 0 has to give the picture itself, and `Length` black.
- `FadingPreview` runs the same code in small on a desktop that is made up, only while it is in sight.
- `SleepWatch` takes over when Sleep is chosen in Windows. A sleep that has begun can't be held up, so the click or key itself is caught, with hooks that exist only while the Start menu or the shutdown window is in front, on a thread of their own. The entry is known by the word Windows uses for it (`shutdownux.dll`, text 3019). Not caught: the lid, the timer, the lock screen, and touch.
- The power button: Windows tells no program of a press. But its ACPI driver notes every one for diagnosis (`Microsoft-Windows-Kernel-Acpi`, event 24; found on 2026-12-21), also when the action of the button is "do nothing". Only administrators may read that, so there is a service, `DynaButton` (`ButtonService`, in the same exe as `DynaPower`). `PowerButton` connects to it. While it is connected, the service sets the actions that mean sleep to "do nothing" (`ButtonActions`) and tells of presses (`ButtonLog`).
- A sleep button is told the same way, or comes as a key (`VK_SLEEP`), which Dyna takes as a hot key while it is connected.
- `AutomationElement.FromPoint` looks through the Start menu and names the window behind it, so `SleepWatch` asks the window under the mouse (`WindowFromPoint`) for its entries.
- The setup offers the buttons too. With a brand that needs `DynaPower` for its modes, both services are installed with one question of Windows (`/install /install-button`).
- The button must never stop working. The service gives it back when the pipe closes, when Dyna doesn't answer a press within 2 seconds, when the service ends and when Windows shuts down. What it took is in `HKLM\SOFTWARE\Dyna\Button`, and the service starts with Windows for a moment to give back what a power failure left. Dyna lets go on the lock screen and while the screen is off, so that the button wakes the PC.
- The window is cloaked until its first picture is there. Afterwards it closes itself when a key or the mouse is touched, or after 15 seconds, so that nobody is left with a black screen.
- Black letters can't be seen on a dark screen, so those at the head have a faint light around them where the screen is darker than that.

## Sending to the phone

- A drag is noticed from outside: while files are dragged, Windows gives the mouse to a hidden window (`CLIPBRDWNDCLASS`) of the program they come from. `DragWatch` looks at every thread of the program in which the button went down, because some drag on another one.
- Explorer drags only files. In other programs it may be text or a link, so a nearly see-through window is put under the moving mouse for a moment, and Windows tells it what is dragged. Recorded with File Pilot 0.6.8 (files, known after about 0.1 s) and Chrome (text). A program that doesn't use Windows' own drag and drop, or runs as administrator, can't be noticed.
- A picture in a browser, or the attachment of a mail, is no file on the disk. Such programs describe it (`FileGroupDescriptorW`) and hand it over (`FileContents`), and `Dragged` saves it to `%TEMP%\Dyna\shared` for at most about an hour. Nothing is downloaded. Links come the same way, as a `.url` file, and are left alone.
- Text becomes a file in `%TEMP%\Dyna\shared`, which is deleted once it is sent, so all ways can take it. LocalSend gets it as a message (`preview`). No app can write to the clipboard of a phone from a PC by itself: for that, Dyna puts it in Windows' clipboard, marked with `CanUploadToCloudClipboard`, and Windows passes it on if that is set up (`Phones.PassesClipboard`). Whether it has arrived can't be told.
- The phones are found, never assumed: those of Phone Link in Windows' list of synced folders (`SyncRootManager`, names beginning with `CrossDevice`), those of Bluetooth among the paired devices, and those of LocalSend were chosen by the user.
- **Phone Link** shows the phone as a folder. A copy into it (`Phones.FolderOn` says where, by the type of the file) is done at once, but then Windows still has to send it. `System.StorageProviderState` tells: 4 and 10 while it waits, 2 when the phone has it. Measured on one phone: 40 MB in 10 s. There is no progress to read of one file; of several, Dyna counts those that have arrived. Dyna can't delete there.
- **LocalSend** has a public protocol (version 2). It answers "busy" during another transfer, so `Sharing` lets one drop after the other through, as with Bluetooth. A phone is known by the fingerprint of its certificate, not by its address or name. Dyna only calls and never listens, so the firewall has nothing to ask. The network is searched only when the user asks, or when a chosen phone doesn't answer at its last address.
- **Bluetooth** is OBEX Object Push (`ObexPush`), which phones have had since before apps.
- Only the Phone Link way has been tried with a real phone so far. The other two are tested against the other side of their protocols in `Dyna.Tests`.
- **Quick Share** is not built. Windows can send the Bluetooth call that wakes it, but no phone has answered yet. Its own protocol is documented by [NearDrop](https://github.com/grishka/NearDrop/blob/master/PROTOCOL.md).
- Microsoft's own "Drag Tray" at the top of the screen would be in the way. It is being removed from Windows; until then it can be switched off in the settings under Nearby sharing.

## Bluetooth devices

- A `DeviceWatcher` over the paired devices, classic and low energy. Its filter must contain `IssueInquiry:=False`, or Windows searches the air for new devices the whole time.
- Mice, keyboards, gamepads and phones say what they are. Earbuds, headphones, headsets and wireless microphones mostly all report "headset" (class 4/1), so for sound the name decides, and without a telling name the settings ask.
- A device is known by its name, also in `settings.json`. A headset has one entry for each kind of Bluetooth, and a mouse gets a new address with every pairing. Two devices with the same name therefore count as one.
- Connecting is told at once, disconnecting after 2 seconds, so that short interruptions are not. A mouse that disconnects when idle is told too.

## Control panel

- Wi-Fi and Bluetooth: `Windows.Devices.Radios`. Volume: Core Audio. Brightness: the `\\.\LCD` device, for the built-in screen only.
- Airplane mode has no public API. `IRadioManager` is the undocumented one Windows uses itself; if it goes away, the button is disabled.
- System mode: from an extension, or else Windows' own power modes. See [EXTENSIONS.md](EXTENSIONS.md). On ASUS laptops Armoury Crate publishes the mode in `HKLM\SOFTWARE\ASUS\Armoury Crate Service\ThrottlePlugin\External` (`SelectedMode`: 2 Silent, 4 Performance, 8 Turbo, 16 Manual), read-only for others. The extension sends the signal of Fn+F5, about 35 ms for each mode on the way. Writing the mode to the hardware directly would leave Armoury Crate, its power plans and its fan curves behind.
- The panel is read when the island opens, before it is clicked. Filled in later, it would grow while it opens.
- Sleep: `SetSuspendState`, or turning the screen off where modern standby refuses it.

## Notifications

- `UserNotificationListener` works without package identity, except for its event, which fails with 0x80070490.
- So the box is the signal: Windows keeps one window for it and uncloaks it. It is found by its program, ShellExperienceHost, and its width, because its title is translated. Only then is the list read. This also keeps Windows' own rules.
- Buttons are not told to other apps. They are read from the hidden box with UI Automation (`VerbButton`) and pressed there, so they work only while it is open. `BuddyButton` sends the text of an input field and is left out.
- The logo does what a click on the box does. While the box is there, the toast itself (`NormalToastView`) is invoked in it. Later, `NoticeOpen` reads its `launch` from Windows' `wpndatabase.db` (the same number as `UserNotification.Id`; not documented) and calls the app's `INotificationActivationCallback`, as Windows does. Its class is in the registry, with the link in the Start menu, or in the package. Apps without one, such as Phone Link, are opened with the same arguments.
- Windows shows one box after the other, about 6 seconds each, so the buttons of a second notification would come too late. One without buttons is sent to the notification center as soon as another one waits behind it, and an island stays until its own box has come. Buttons are ignored in the first moments of a box, so a press is held back until then.
- Windows' notification center has the same class, owner and width as the box. It starts at the top of the screen, the box doesn't.
- The box is hidden by making that window fully transparent, also for the mouse. No setting of Windows is changed.
- There is no documented way to keep another app's box from appearing, and administrator rights would not add one.
- Phone Link sends the same notification several times within seconds; repeats within 10 s are dropped.
- Desktop apps give no logo there; their icon comes from the Start menu's folder.

## Dyna and Snipper

Snipper is an extension of Dyna and has priority: it is always above Dyna and can capture it.

- Dyna's islands must not hide themselves from captures (`SetWindowDisplayAffinity`). Only the covers of the sleep animation do, or waking up could not picture what is under them, and the liquid glass under the islands, or it would see itself.
- Windows sometimes lets a topmost window sink below normal ones although it keeps its mark. Twice a second, Dyna looks whether a normal window is above the island, and goes back up.
- When Dyna opens, it goes directly below the lowest topmost window whose title starts with "Snipper". Snipper has to keep such titles.
- `Motion.cs`, `Island.cs` and the styles are copies, trimmed to what Dyna uses. They should become one shared library when the two are packaged together.

## Updates and old versions

Every update is a whole Dyna, never "the changes since the last one", so people may skip as many versions as they like. An old version knows only this: ask GitHub for the newest release, take `Dyna.exe` from it, check it, start it without arguments. All that comes after is the work of the new one.

Old versions can't be changed any more, so these stay as they are for good:

- the GitHub account and the name of the repository, which every version has built in and checks
- a file named exactly `Dyna.exe` in the newest release, under a tag like `v5.9.0`, that works on its own
- started without arguments, it takes the place of any older version
- the place, `%LOCALAPPDATA%\Programs\Dyna\Dyna.exe`, and the signals `Local\Dyna.Quit` and `Local\Dyna.Settings`

Since 5.9.0 Dyna's .NET is a folder next to it, `runtime\<version>`, and not inside the exe. `Dyna.exe` in a release is `Dyna.Setup`: it carries both and unpacks them. `Dyna-update-<version of .NET>.zip` is Dyna alone, for those who have that .NET. Each .NET has a folder of its own and the exe is copied last, so an update that is interrupted leaves the version before whole. Which .NET it is comes from the SDK in `global.json`. Changing it makes the next update the large one for everybody, so do it for security fixes and not with every release.

Saved data, for whoever comes from an old version:

- Only add, with a default. Never use a name again for something else.
- Look what is there instead of assuming which version was before: `Installer.Register`, `Installer.CleanUp` and `BrowserSetup.Register` run at every start.
- Where a format has to change, keep the code that reads the old one for good, as `ScreenTime` does with its first files. `Settings` has no number of its format yet; a file without one would be the first.

`tools/jump.ps1` tries it before each release, on a machine of GitHub: from 0.9.0, 4.0.0 and the last version, the small update, uninstalling, a PC without Dyna, and a repair. If one fails, nothing is published. A branch named `test/...` runs it without publishing.

## Files

| File | What it holds |
|---|---|
| `Dyna.App/App.xaml` | Colours and styles |
| `Dyna.App/App.xaml.cs` | Start, tray icon, opening and leaving |
| `Dyna.App/IslandWindow`, `IslandItem.cs`, `Slot.cs` | The row of islands, what can be in it, and the room for each with its size and length |
| `Dyna.App/Lines.cs` | Where the parts of the one island are, and its movement |
| `Dyna.App/Spread.cs` | The line of a sleek island, whose last parts move to its end when it is longer than its content |
| `Dyna.App/StatusView`, `NoticeView`, `ArrivalView` | The sleek status island, a notification, and a device or the charger |
| `Dyna.App/Island.cs`, `Motion.cs` | The shape, its springs and animations |
| `Dyna.App/Orbit.cs` | The light that runs around the island when the charger is connected |
| `Dyna.App/AudioSources.cs`, `AudioView` | Which audio islands there are, and what is in one |
| `Dyna.App/Media.cs` | What is playing, controls, loudness, VLC |
| `Dyna.App/Bars.cs`, `Marquee.cs` | The moving bars; text that runs past when it is too long |
| `Dyna.App/WhatsAppLink.cs` | What a click on a message of WhatsApp Web opens |
| `Dyna.App/Lid.cs` | Closing the lid does nothing while the PC is about to go off |
| `Dyna.App/ControlPanel`, `Level.cs`, `ModeGlyph.cs` | The control panel, its sliders, and the moving drawings of the modes |
| `Dyna.App/Controls.cs`, `WindowsModes.cs` | The Windows calls behind it |
| `Dyna.App/Extensions.cs` | Finding, loading and choosing extensions |
| `Dyna.Extensions/IExtension.cs` | What an extension has to provide |
| `Dyna.Asus/`, `Dyna.Lenovo/`, `Dyna.Hp/`, `Dyna.Samsung/` | The system modes of the brands, see [EXTENSIONS.md](EXTENSIONS.md) |
| `Dyna.Power/`, `Dyna.Extensions/PowerHelper.cs`, `Dyna.App/PowerSetup.cs` | The helper services, for brands that need an administrator and for the power button, how they are asked, and how they are installed |
| `Dyna.App/SetupWindow`, `PcCheck.cs` | The setup, and what works on this PC |
| `Dyna.App/BrowserTabs.cs`, `Browsers.cs`, `BrowserSetup.cs`, `BrowserWindow` | What browser tabs play; putting the extension in place; the guide for adding it |
| `Dyna.Browser/`, `Dyna.Link/Program.cs` | The browser extension, and its connection to Dyna |
| `Dyna.Setup/` | The `Dyna.exe` people download: unpacks Dyna and its .NET and starts it. Its project makes both files of a release |
| `Dyna.App/Installer.cs`, `Dyna.Unins/Program.cs` | Installing and uninstalling, the same way as Snipper |
| `tools/jump.ps1` | Tries updating from old versions, only on a machine of GitHub |
| `Dyna.App/GitHub.cs` | Finding the newest release of Dyna or Snipper, downloading and checking it |
| `Dyna.App/Updater.cs` | Dyna's own updates: the small file or the complete one; the new exe takes the place of the installed one itself |
| `Dyna.App/SnipperSetup.cs` | Installing Snipper without its windows |
| `Dyna.App/Glyph.cs`, `SmoothScroll.cs` | Icons that are not in Windows' font; calmer scrolling |
| `Dyna.App/CardWindow.cs` | Cards and rows, for the settings and the setup |
| `Dyna.App/Settings.cs`, `SettingsWindow` | Settings, in `%APPDATA%\Dyna\settings.json` |
| `Dyna.App/PanelEditor.cs` | The control panel in the settings, with parts that can be dragged into another order |
| `Dyna.App/Segmented.cs`, `Frameless.cs` | From Snipper: a row of choices, and windows without a title bar |
| `Dyna.App/StatusIcons` | Wi-Fi and battery, used in two sizes |
| `Dyna.App/NoticeOpen.cs` | What a click on a notification opens |
| `Dyna.App/Notices.cs` | Reading notifications, finding one-time passwords |
| `Dyna.App/Phone/` | Sending files to the phone: the ways, the share island, and its card in the setup and the settings |
| `Dyna.App/MutePause.cs` | The mute button pauses the music |
| `Dyna.App/Devices.cs` | Bluetooth devices: what they are, their icons, when they connect |
| `Dyna.App/Status.cs` | Reads battery, charger and Wi-Fi |
| `Dyna.App/Triggers.cs` | When to open, leave and announce; no Windows calls, so it can be tested |
| `Dyna.App/Place.cs` | The 12 places at the edges of the screen |
| `Dyna.App/Sensors.cs`, `SensorView.cs` | Who uses the microphone, the camera and the location, and the island for it |
| `Dyna.App/Heat.cs`, `FansAsk.xaml(.cs)` | When the processor is hot or the fans are fast, and the question about the fans after updating |
| `Dyna.App/ClockTimers.cs`, `TimerView.cs` | The Clock app's timers and focus sessions, and their island |
| `Dyna.App/Theme.cs` | The accent and the colour of the islands |
| `Dyna.App/LiquidGlass.cs` | The window with the liquid glass under the islands, and its look at the screen |
| `Dyna.App/LiquidLens.cs` | Its optics, on pixels |
| `Dyna.App/Openings.cs` | Which windows are apps that open, and the live picture for their animation |
| `Dyna.App/BlurStage.cs` | The window above them, drawn by Windows' compositor, with its blur |
| `Dyna.App/Warp.cs` | Pull out: the way of each line; drawing it and Dust with Direct3D |
| `Dyna.App/Scene.cs` | What Build and Blueprint share: the app's window, its pieces, labels |
| `Dyna.App/Building.cs` | Build: the cursors, and what they do on the screen |
| `Dyna.App/BuildPlan.cs` | Finding an app's parts in its picture, and who builds which when |
| `Dyna.App/Drafting.cs` | Blueprint: the grid, the sketch, and the app square by square |
| `Dyna.App/Ringtone.cs` | The user's own ringtone |
| `Dyna.App/CallHistory.cs`, `RecentCallsView.cs` | The calls Dyna has seen, and the island of the phone that lists them |
| `Dyna.App/StanexSetup.cs` | Installs and updates Stanex (the startup animation, its own repository), its options, and tells Dyna's wake animation when to step aside |
| `Dyna.App/WebWhatsApp.cs`, `WhatsAppAsk.xaml(.cs)` | WhatsApp Web kept running in Edge WebView2 when chosen, and the question about it after updating |
| `Dyna.App/WebCalls.cs`, `Dyna.Browser/calls.js` | WhatsApp Web calls: the extension reads and presses the page, Dyna shows them (`ICalls`) |
| `Dyna.App/RecentView.cs` | The notification island of the bell: Windows' list of notifications |
| `Dyna.App/ScreenTime.cs`, `ScreenTimePage.cs`, `BatteryChart.cs`, `TimelineChart.cs` | Counting, page and charts of the screen time |
| `Dyna.App/DeskHistory.cs`, `DeskView.cs`, `LaneView.cs`, `TimeMachineWindow.xaml` | The time machine: the desktop of any moment |
| `Dyna.App/Calls.cs`, `CallView.cs`, `CallScreen.cs`, `LivePicture.cs`, `AudioOutputs.cs` | Calls of WhatsApp and others, and their island |
| `Dyna.App/Night.cs`, `Nightfall.cs`, `Dust.cs`, `Fadings.cs`, `Movings.cs`, `Spreadings.cs`, `SleepWatch.cs`, `PowerButton.cs` | The darkness before sleep |
| `Dyna.App/Desktop.cs` | Monitors, mouse, window order, full-screen check |
| `Dyna.Tests/Program.cs` | Tests |
| `tools/CodeMap.cs` | Writes `docs/CODEMAP.md`, every type and member with its line, and fills in the lines in `docs/MINDMAP.md`; fails when a name there is gone: `dotnet run tools/CodeMap.cs` |

## Later

Nothing here is built. The shape of a module should be decided when the second one is made.

| Feature | Windows API | Notes |
|---|---|---|
| Phone to PC, and Quick Share | See Sending to the phone | |
| Volume, muting the microphone | Core Audio, through NAudio | |
| Battery of Bluetooth devices | `Windows.Devices.Enumeration` | Not every device reports it |
