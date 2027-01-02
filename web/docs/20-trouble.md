# When something doesn't work
group: Reference

### The island doesn't open
- Rest the mouse at the edge for a moment; passing by isn't enough.
- It stays away over full-screen apps, games and presentations. For films and videos you can change that with {Customisation > Status island > At the edge over full-screen apps}.
- While music plays, the edge doesn't open it. Turn that on with {Audio > Status island next to it}.
- Look in {Customisation > Place and layout} where it is. Between two monitors there is no edge to push against, so choose another place.
- Is Dyna running? Open it from the Start menu. Before version 5.10 it could close by itself some time after the PC woke up. That is fixed, and after a crash Dyna now starts itself again.

### Notifications still come in Windows' box
Switch on {Notifications > Show notifications in Dyna}. Alarms and some calls keep Windows' box on purpose.

### No notifications come at all
Sometimes the part of Windows that shows them hangs. Open Task Manager, find **Windows Shell Experience Host**, end it, and Windows starts it again. If Dyna was ended by force, start it again: only then does Windows get its boxes back.

### A browser tab has no island of its own
Add the extension in {Extensions > Browsers}. If it's there, restart the browser once, and start the video or song again.

### WhatsApp messages don't come to the island
- With WhatsApp kept running in Dyna, open {WhatsApp > Its window}, click **Show**, and see in WhatsApp's own settings that notifications are on. Dyna switches them on once by itself, since version 5.4.2.
- With WhatsApp Web in your browser, allow notifications for it there, and switch them on in WhatsApp's own settings too.
- With both, messages come through the browser, if [the extension](#browser) is there.

### WhatsApp rings twice
- With WhatsApp Web open in your browser, reload [Dyna's extension](#browser) when Dyna asks for it. Since version 5.7.1, Dyna's own WhatsApp then rests. {WhatsApp > State} says so.
- If it still runs, allow notifications for WhatsApp Web in your browser, and reload its page. Until then Dyna keeps its own running silently, so that no message is missed.

### A WhatsApp call isn't shown in the island
- Check {Notifications > Calls in Dyna}.
- In WhatsApp Web, the language has to be English.
- Still nothing? Switch on {Notifications > Note how call windows are built}, let the call come once more, and send us `%LOCALAPPDATA%\Dyna\calls.txt`. It holds the names of buttons, never who called.

### The power button goes straight to sleep
Click **Allow** in {Customisation > Sleep}, next to *Also for the power and sleep buttons*, and confirm Windows' question.

### The snowflake is missing
Hibernation is off in Windows. See [the controls](#controls).

### My timer isn't shown
Dyna reads the Clock app in English only. Open the Clock app on its Timer page once.

### Windows warns about the file
Dyna isn't signed yet, because a certificate costs money. Click **More info**, then **Run anyway**. Take the file only from [our releases](https://github.com/Shashwat-Gupta57/Dyna/releases/latest).

### Something else
[Report a problem](https://github.com/Shashwat-Gupta57/Dyna/issues/new) with your PC's model and what you did.
