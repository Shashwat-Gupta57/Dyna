# Update and uninstall
group: Reference

### Updates
An installed Dyna looks for a new version every hour, checks the file against GitHub's checksum, and installs it when nothing of Dyna is on screen and no full-screen app runs. It doesn't do so on metered connections. {Updates > Update automatically} turns it off, and **Check for updates** looks right away.

An update is about 10 MB. Only when it brings a newer .NET, which Dyna runs on, it is the complete file of about 84 MB. The same goes for the update from any version before 5.9.0.

It doesn't matter how old your version is: each update is a whole Dyna, so it goes straight to the newest one and your settings stay. We try that with old versions before each release.

Opening a newer `Dyna.exe` by hand works too. Your settings stay. What older versions left in Windows' Temp folder is cleared at the next start.

If Dyna doesn't start any more, because files of it are missing, download `Dyna.exe` and open it. It puts back what is missing.

### Uninstall
1. In {Notifications}, allow every app again whose microphone you stopped.
2. Open Windows' settings, **Apps**, **Installed apps**, find Dyna and choose **Uninstall**.
3. Remove the extension in your browser, if you added it.

Your settings are kept in case you come back. Your screen time and recent calls are deleted.

### Where things are

| What | Where |
|---|---|
| The program | `%LOCALAPPDATA%\Programs\Dyna` |
| Your settings | `%APPDATA%\Dyna\settings.json` |
| Screen time, 30 days | `%LOCALAPPDATA%\Dyna\screentime` |
| Recent calls | `%LOCALAPPDATA%\Dyna\recent-calls.json` |
| When the PC was shut down or hibernated, only times | `%LOCALAPPDATA%\Dyna\power.txt` |
| WhatsApp Web's sign-in, if you use it | `%LOCALAPPDATA%\Dyna\whatsapp` |

### Start it without the settings
`Dyna.exe --background` starts Dyna without opening its settings.
