# Dyna

A dynamic island for Windows 11. It comes from the edge of the screen, at the top centre or at one of 11 other places, and shows what is playing, notifications, and the time, Wi-Fi and battery.

**[dyna.talken.in](https://dyna.talken.in/)**: see it move, and read the [docs](https://dyna.talken.in/docs.html).

**[Download Dyna](https://github.com/Shashwat-Gupta57/Dyna/releases/latest)** · [Install guide](#install) · [What it does](#what-it-does) · [Privacy](#notifications-and-privacy)

## Install

You need Windows 11, 64-bit. Nothing else: .NET and everything Dyna needs is inside the one file.

1. **Download** `Dyna.exe` from the [latest release](https://github.com/Shashwat-Gupta57/Dyna/releases/latest), under Assets.
2. **Open it.** The file isn't signed, so Windows may say *Windows protected your PC*. Click **More info**, then **Run anyway**. Your browser may also
   ask whether to keep the file; choose **Keep**.
3. **The setup** opens. It first checks what works on your PC (a green tick for each feature). Then choose what you want; everything is switched on
   except the desktop shortcut:
   - **Extensions:** the one made for your laptop's brand, for its system modes, and **Snipper** for screenshots and screen recording.
   - **Browser extension:** one switch for each browser it found. It gives every tab that plays something its own audio island.
   - **Sleep:** the animation also for the **power and sleep buttons**.
   - **Your phone:** the ways to send files to it (Phone Link, LocalSend, Bluetooth, the clipboard for text).
   - **Options:** start with Windows, screen time, desktop shortcut.
4. **Click Install.** Dyna installs for you only, without administrator rights, to `%LOCALAPPDATA%\Programs\Dyna`. If you chose the power
   and sleep buttons, or your laptop's brand needs it for its modes, **Windows asks once for permission** for a small helper. If you say no, the
   rest works, and the settings offer it again.
   **Run without installing** uses Dyna from where the file is, without changing anything.
5. **The browser guide** follows, once for each browser you chose, because browsers let only you add an extension:
   1. Click **Open**: the address of the browser's extensions page is copied, paste it at the top of the browser.
   2. Switch on **Developer mode** on that page.
   3. Click **Show folder** and drag the folder called *Browser* onto that page.
   The guide notices when it's done. You can do it later in Dyna's settings, under Extensions.
6. **Done.** Dyna shows itself once at the top of the screen. From now on:
   - **Open it** by pushing the mouse against the middle of the top edge and resting it there for a moment.
   - **Settings:** click Dyna's icon in the notification area at the bottom right (behind the arrow if it's hidden), or open Dyna again from the Start
     menu. **Quit:** right-click that icon, then Exit.

### After installing

- **Updates:** an installed Dyna looks for a newer version every hour, downloads it at once (about 10 MB; about 85 MB when it also brings a newer .NET), checks it against GitHub's checksum, and installs it when nothing of Dyna is on screen and no full-screen app is running. Not on metered connections. **Update automatically** in the settings turns it off; the button above it updates by hand.
- **Snipper** is downloaded from its GitHub releases and checked against GitHub's checksum before it runs. It needs Snipper 2.5.0 or newer.
- **Browser extension:** offered for each browser in the setup, which then guides through the last step in each one. Windows hears of only one playing tab per browser. With the extension, every tab that plays something has its own audio island, with its own controls. Dyna finds all browsers of the PC and guides through the last step, because browsers let only you add an extension: in the settings under Extensions.
  - **Chrome, Edge, Brave, Vivaldi, Opera** and every other browser of the Chromium family: works now. Tested with the first three.
  - **Firefox, Zen** and others of that family: the extension works there (tested with Firefox), but they take only extensions signed by Mozilla, which is still to come.
  - A player that was already running before the extension came may only appear when it is started again.
- **Lenovo gaming and HP laptops** let only administrators switch the system mode. Dyna installs a small helper for that if you allow it; Windows asks once. The extensions for Lenovo, HP and Samsung are new and have not been tried on many models: [docs/EXTENSIONS.md](docs/EXTENSIONS.md).
- **Uninstall** in Windows settings, Apps, Installed apps. Your settings are kept in `%APPDATA%\Dyna`; the history of your screen time is deleted. Remove the extension in the browser itself.
- The exe is not signed, so Windows may warn you the first time.


### If something doesn't work

- **The island doesn't open:** it stays away over full-screen apps, games and presentations, and while music plays unless you allow it in the
  settings under Audio. Check the place in the settings under Customisation; between two monitors there is no edge to push against.
- **The power button or sleep key goes straight to sleep:** in the settings under Customisation, Sleep, click **Allow** next to *Also for the power
  and sleep buttons*, and confirm Windows' question.
- **Notifications still come in Windows' box:** in the settings under Notifications, switch on *Show notifications in Dyna*.
- **A browser tab has no island of its own:** the extension isn't added yet, or it is still the old one after an update. Dyna then shows how to reload it; restarting the browser does the same.
- **Anything else:** [open an issue](https://github.com/Shashwat-Gupta57/Dyna/issues/new) with your PC's model. The setup's **Ask the developer**
  fills that in for you.

## What it does

- **Open it:** push the mouse against the edge where it is; at first that is the middle of the top edge. While an audio island is there, it stays away unless you switch it on in the settings under Audio. It leaves when the mouse does. The battery is green while charging, orange with energy saver on, and red at 20% or less.
- **Always there:** pin the status island to the screen, or let it come whenever only the desktop is seen, in the settings under Customisation > Status island. Games, films and presentations still have the screen to themselves.
- **Every so often:** the status island can also show itself for a few seconds every 15 min, 30 min, 1 h or any number of minutes, only when no other island is out. Choose in the setup or in the settings under Customisation > Status island.
- **Status island, expanded:** click the island then. It has brightness, volume, the system modes (those of ASUS, Lenovo, HP and Samsung laptops, elsewhere Windows' own), Wi-Fi, Bluetooth, airplane mode, Focus, sleep, hibernate and settings. Hibernating saves everything that is open and switches the PC off; the snowflake is only there if Windows allows it (`powercfg /hibernate on` as administrator).
- **Timers and focus sessions:** a timer or focus session of Windows' Clock app gets its own island with a ring and the time left, instead of Windows' small floating timer. Click it for Pause and End, or pin it so that it stays on the screen; otherwise it comes for a moment as it starts, and whenever you push the mouse against the edge. For now it reads the Clock app in English only. While the Clock app shows only its floating timer, Dyna counts on by itself, without the buttons.
- **Focus:** for working undisturbed. A notification is only a bell for a moment, music only its moving bars, and an app that uses the microphone only its sign. A focus session of Windows switches it on too.
- **Theme:** eight accent colours, among them Windows' own, and islands in black, graphite, see-through glass, a dark tint of your wallpaper, or **liquid glass**, which bends and softens what is behind it, in the settings under Customisation.
- **One island for everything:** if several islands are too many for you, let all of them share one. It gets longer when something joins, and taller when the screen isn't wide enough. In the settings under Customisation > Place and layout, *Islands at once*.
- **Size and length:** each kind of island (status, audio, notifications, calls and so on) can be made smaller or larger, from 50% to 500%, and the sleek ones longer, up to 500%. Type a number or use − and +, in the settings under Customisation > Size and length. Islands that would be too large for the screen become smaller to fit.
- **Place:** top, bottom, left or right edge, and three places along each, in the settings under Customisation. At the sides the islands stand below each other. At the bottom they stay above the taskbar. At the top right they leave the window buttons free. **Orientation** stands the sleek status, audio and charging islands upright; those with sentences stay horizontal.
- **Calls:** a WhatsApp (also in WhatsApp Web, with the browser extension) or Telegram call comes in the island, with a red button to decline and a green one to answer. The app's own call window is hidden. While talking, the island shows who it is and how long; click it to mute, turn on the camera, share the screen, choose the speakers (for the whole PC), show WhatsApp's window, or hang up. When WhatsApp's window is shown, the green receiver in the status island brings the island back. A video call is shown in the island, larger when it is clicked, or on the whole screen. Other apps work too if they tell Windows about a call with its own kind of notification. If Dyna doesn't recognise the buttons of a call, it leaves everything as it was. The switch is in the settings under Notifications.
- **Ringtone:** choose any sound file for calls in Dyna, in the settings under Notifications. WhatsApp's and Telegram's own ring is silent meanwhile; a browser's isn't, because it plays your other tabs too.
- **Windows key:** the status island comes with the Start menu, beside music that is playing, and leaves with it. Turn it off in the settings under Customisation > Status island.
- **Opening apps:** let every app you open come out of a blur (*Deblur*), or be pulled out of the edge of the screen like a cloth (*Pull out*), from one of twelve places or a random one each time, with those left out that you don't like. Or cursors put it together piece by piece, as Stanex does with your desktop (*Build*), it comes together out of dust, from the side you choose (*Dust*), or it is drawn on a grid first, which then withdraws (*Blueprint*). *Random* takes another one each time, from those you choose. When you close an app, the same animation plays backwards (it can be switched off). Several apps can open at once. A click skips Build and Blueprint. Choose it, and its speed, in the settings under Customisation > Opening apps. Closing plays it backwards, and so does minimising; bringing an app back plays it forwards again.
- **Sleep, hibernate and shut down:** an animation darkens the screen first, and then the PC sleeps, hibernates or shuts down. The snowflake in the expanded status island hibernates. In the settings under Customisation there are eleven ways, each shown in small: letters of darkness fall over it, it turns to dust, it blurs, a wave from the middle wipes it away, a dark light comes from the top and flashes, it goes through a shredder, a zip opens it, it falls off, it closes like a lid, it decays block by block, or the light of a mirror ball takes it. Random takes another one each time, from those you choose. Any key or click brings it back. When the PC wakes up, the screen comes back with the same animation backwards (it can be switched off). It comes when you choose Sleep, Hibernate or Shut down in the Start menu or in the window that Alt+F4 opens on the desktop (Restart is left alone); that can be switched off. It can also come when the power button or a sleep button is pressed, if you allow a small helper in the settings; Windows has the buttons back whenever Dyna isn't running, and on the lock screen. Closing the lid goes straight to sleep. The picture of the screen for this is only in memory, never saved. It can be tried and switched off there; it also stays away when Windows' animation effects are off.
- **Looks:** the settings offer three batteries and three designs of the expanded status island, whose parts can be dragged into another order.
- **Settings:** start Dyna again, click its tray icon, or use the gear in the control panel. `--background` starts it without them.
- **Side by side:** whatever comes up gets its own island next to the others, and they make room for each other.
- **Plugged in:** connecting the charger shows the charging island with the battery, while a light runs around its edge.
- **By itself:** for 4 seconds when the charger is disconnected, the battery falls to 20% (and 10%, when the battery alerts are off), or Wi-Fi is lost or back.
- **Audio island:** a sleek one with the cover, the title and moving bars stays while something plays. It stays sleek when something new plays; the settings can have it expand for a moment then. Rest the mouse on it to expand it, with the position and controls; click the position to jump. The loop button on the left plays the same thing again and again until you switch it off (not for VLC). Every app that plays gets its own, side by side; the more there are, the smaller they get. An island leaves 8 seconds after pausing. The small arrow hides one until it stops. The time, Wi-Fi and battery at its top right open the expanded status island; when the mouse leaves that, the audio islands are back. The note in the status island opens the audio island whenever there is something to play.
- **No island for what you choose:** every website and app has its own switch in the settings under Audio, such as YouTube, Instagram, Twitch or Spotify. Switched off, it plays as always but never gets an audio island. Websites need the browser extension. Suggested by Ishaan D. Upadhyay.
- **Your font:** choose how the text in the islands looks: a few ready ones, any font on your PC, or your own .ttf or .otf file. Every font is fitted to the islands. In the settings under Customisation, Font. Suggested by Ishaan D. Upadhyay.
- **Bars that follow the beat:** each bar of the audio island moves with its own part of the music: the left ones with drums and bass, the middle ones with voices, the right ones with cymbals. If you like it calmer, let them follow only the volume. The setup and the settings under Audio show both with a moving picture. For this Dyna hears what the PC plays, never the microphone, and nothing of it is saved or sent. Suggested by Ishaan D. Upadhyay.
- **Audio only when you need it:** if you like, the audio island comes only when the app or browser tab that plays is out of sight: minimised, covered by other windows or behind another tab. Switch it on in the settings under Audio. Suggested by Akrit P. Rawat.
- **Sensor island:** when an app starts to use the microphone, the camera or your location, a slim line says so once, all in one island. Click it for the details of each app. While something is in use, the status island has a small green icon for it; click that for the details again.
  - **Microphone:** Stop gives that one app silence, at once. Windows remembers this, also without Dyna, until you press Allow there or in the settings under Notifications. Allow everything again before you uninstall Dyna.
  - **Camera and location:** other programs can't take these from a single app. Block in Windows opens the right page of Windows' settings, and Close app ends the app.
  - Newer Insider versions of Windows no longer say which app asked for the location; then it says "An app". Uses by services of Windows are left out.
- **Sensor alerts:** the sensor island says when 75, 90, 95 or 100% of the RAM is used, and when 50, 30 or 10% of the battery is left. If you want, it also says when the fans reach a speed you choose, and when the CPU reaches 75, 85 or 95 °C. In the settings under Notifications. Fans and CPU so far only on ASUS laptops with Armoury Crate.
- **Screen time:** how long you used each app, window and browser tab, day by day, with the battery over the day and how much of it went while each app was in front. A timeline shows from when to when each app was in front, and which were open behind it. Its **time machine** rebuilds the desktop of any moment, with every window where it was: drag the time, or play the day. The boxes are drawn from places and sizes, there are no pictures of the screen; days before version 2.7 only know the apps. In the settings under Screen time; click an app for its windows. An app in the background gets no share of the battery. Time without a key or the mouse counts for 3 minutes, and during films.
- **Notifications** appear in the island instead of Windows' box. How long the sleek one may get (up to 500%) and on how many lines (up to 3) is in the settings under Notifications, also for single apps. Click one to read all of it, click again to put it away, or the ✕ to remove it from Windows' list too. Click the app's logo for what a click on Windows' own notification does, such as opening that chat. One-time passwords are shown as "OTP is: 123456 from SENDER". The others stay in Windows' notification list. Their buttons are shown too and can be pressed for as long as Windows keeps its own box open, usually 6 seconds; those that send a typed text are left out. **Mute** one that keeps coming: open it and press the bell with a line through it, and those with the same title from that app aren't shown again (undo it in the settings under Notifications).
- **Recent notifications:** the bell in the expanded status island opens a list of the notifications in Windows' list, newest first. Click one to open it.
- **Recent calls:** the phone in the expanded status island lists the WhatsApp and Telegram calls Dyna has seen, with the app's icon, missed ones in red, and a button to call back (WhatsApp through WhatsApp Web, with the browser extension). Kept only on this PC.
- **WhatsApp without a browser (if you want):** Dyna can keep WhatsApp Web running in the background, so its calls ring and its notifications come with your browser closed, and calling back works. You sign in once with your phone. It takes a few hundred MB of memory, and gives part of it back while nothing happens. While WhatsApp Web is open in a browser with the extension, Dyna's own rests, so nothing rings twice, and it starts again when you close it there. It is off unless you choose it in the setup or under Settings > WhatsApp, where you also see how much it uses. The WhatsApp app for Windows can only receive calls in Dyna.
- **Performance:** Settings > Performance shows the memory Dyna holds and the processor it uses, live.
- **Stanex (optional):** after each power-on, from shutdown or hibernation, your desktop builds itself, put together by eight cursors. It is its own small app ([Stanex](https://github.com/Shashwat-Gupta57/Stanex)); Dyna offers it in the setup and under Settings > Extensions, keeps it up to date, and keeps the screen black for it after hibernation. To be there before your desktop is seen, Stanex starts in place of Explorer when you sign in and starts Explorer itself; **Black before the desktop** there turns that off.
- **Send to phone:** drag files in Explorer, on the desktop or in another file manager such as File Pilot, or a picture straight from a web page, and the share island comes to drop them on. Drop more while something is still being sent: every drop gets its own line in the same island. Select text anywhere and drag it, and the island offers **Copy to phone** (see Clipboard below). Nothing of Dyna is needed on the phone. There are several ways, set up in the setup or the settings under Your phone; when one doesn't work, the island offers the others:
  - **Phone Link**, the easiest: switch on "Show mobile device in File Explorer" in Windows' settings under Mobile devices. Files are sorted on the phone: images into `Download/Dyna/Images`, videos into `Download/Dyna/Videos`, everything else into `Download/Dyna`. Each can be another folder, and you can give certain endings such as pdf their own, in the settings under Phone.
  - **Clipboard**, for text: Windows sends its clipboard on to the phone. It needs Sync across your devices in Windows' settings under Clipboard, and on the phone the Microsoft SwiftKey keyboard with clipboard sync and the same Microsoft account; with some phones, Phone Link does it alone. With LocalSend, text comes as a message with a button to copy it, and the other ways send it as a text file.
  - **LocalSend**, fast: the free app of that name, open on the phone and in the same network. Find the phone once in Dyna's settings.
  - **Bluetooth**, slow but without Wi-Fi: the phone has to be paired.
- **Short videos:** YouTube Shorts, Instagram, TikTok and Facebook Reels get no island, unless you switch that on in the settings, under Audio. This needs the browser extension.
- **Mute button:** pauses what plays, and pressed again it goes on. Only what was playing, and not when the volume is turned up instead.
- **Bluetooth devices:** one that connects or disconnects is shown by its icon and name. While connected, it has an icon next to the time. Dyna tells earbuds, headsets, mice, keyboards and others apart. Many sound devices all call themselves a headset; for those you can choose in the settings what they are, or give any device one of 15 other icons.
- **Not** over full-screen apps, games or presentations. If you like, resting the mouse at the edge opens it over a film or video in full screen: in the settings under Customisation, Status island. Suggested by Akrit P. Rawat.
- **Quit:** right-click its icon in the notification area, then Exit.

## Notifications and privacy

For the sensor island, Dyna asks Windows which apps use the microphone, the camera and the location. It never opens any of them itself. Screen time is names, times and places of windows only: Dyna asks Windows which windows are open, where they are and which is in front, and reads its title. It never takes screenshots and never records the screen. It counts only if you switch it on, in the setup or the settings. It is kept for 30 days in `%LOCALAPPDATA%\Dyna\screentime`, never leaves the PC, can be deleted in the settings, and is deleted when you uninstall Dyna. Tabs are known by the title of the window; private browser windows are only counted, not named. The sleep animations and the liquid glass look need the picture of the screen; it is only in memory, never saved or sent. Dyna reads notifications only to show them. Of them it keeps only the names of the apps that sent one, and the titles you mute, on this PC, and sends nothing anywhere. It goes online only to GitHub, for its own updates and those of Stanex, which you can turn off, and for Snipper and Stanex when you choose them; and to WhatsApp, only if you let Dyna keep WhatsApp Web running. Files for your phone go straight to it over your own Wi-Fi or Bluetooth, or through Microsoft's Phone Link. Dyna looks for LocalSend in your network only when you ask for it, or when a phone you chose has moved to another address. The browser extension looks at what plays in web pages, passes title, artist, cover and position to Dyna on this PC, and sends nothing anywhere else. It isn't active in incognito windows unless you allow it there. **Ask the developer** opens a page with your PC's model and what is missing; nothing is sent unless you send it.

- Windows' box is made invisible while Dyna runs, and given back when it exits. If Dyna is killed, the box stays invisible until Dyna is started again or you sign out.
- Alarms keep Windows' box, and so do calls that Dyna doesn't recognise. So does any notification that Windows keeps open until it is answered, after 35 seconds.
- Windows' do not disturb, and apps turned off in its settings, work as before.

## Build

Needs the [.NET SDK](https://dotnet.microsoft.com/download) of the version in `global.json`. The first line makes both files of a release: `Dyna.exe`, which holds everything, and the small update for a Dyna that is already installed.

```
dotnet publish Dyna.Setup -c Release -o dist
dotnet run --project Dyna.Tests
```

Every feature in detail: [docs/FEATURES.md](docs/FEATURES.md). Every class and function with its line: [docs/CODEMAP.md](docs/CODEMAP.md), made by `dotnet run tools/CodeMap.cs`. Why it is built this way: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Support for other brands: [docs/EXTENSIONS.md](docs/EXTENSIONS.md).

## Licence

[GPL-3.0](LICENSE). You may use, study, share and change Dyna; if you share a changed version, it must stay under the same licence. It comes without any warranty. Components by others are listed in [third-party notices](THIRD-PARTY-NOTICES.md).
