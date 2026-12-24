# Update and uninstall
group: Reference

### Updates
An installed Dyna looks for a new version every hour, checks the file against GitHub's checksum, and installs it when nothing of Dyna is on screen and no full-screen app runs. It doesn't do so on metered connections. {Updates > Update automatically} turns it off, and **Check for updates** looks right away.

Opening a newer `Dyna.exe` by hand works too. Your settings stay. What older versions left in Windows' Temp folder is cleared at the next start.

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
| WhatsApp Web's sign-in, if you use it | `%LOCALAPPDATA%\Dyna\whatsapp` |

### Start it without the settings
`Dyna.exe --background` starts Dyna without opening its settings.
