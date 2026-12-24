# How it works inside
group: For developers

Dyna is written in **C# on .NET 10**, and its framework is **WPF**. It talks to Windows directly and has only three packages: NAudio.Wasapi for sound, WebView2 for WhatsApp in the background, and EventLog to tell a power-on from waking up.

### Which framework, and why

| Option | Why, or why not |
|---|---|
| C#, .NET 10, WPF | Chosen. Windows' interfaces are called directly, and Snipper's springs and styles carried over |
| C++ with DirectComposition | The leanest, but everything visible would have to be written again |
| WinUI 3 | A poor fit for see-through windows that let clicks through |
| Electron or Tauri | A browser engine in memory all day, and native helpers for every system function |

### The loop
1. A timer looks at the mouse every 60 ms. There is no mouse hook, which would sit in the path of every movement.
2. `App.Tick` asks every source, such as music, calls, notifications and sensors, and makes a list of the islands that should be there.
3. `IslandWindow.Show` takes that list and brings islands in, changes them or takes them away.
4. Each island has a `Slot` in one see-through window as wide as the screen, so they move aside for each other.

### How each part knows

| Feature | Where it comes from |
|---|---|
| Music | Windows' media sessions, the browser extension, and VLC's window title |
| Notifications | Windows' notification list. The box itself is only the signal that one has come |
| WhatsApp and Telegram calls | The app's call window, hidden and read with UI Automation, the interface screen readers use |
| WhatsApp Web calls | The page, read by the extension |
| Timers | The Clock app's window, read with UI Automation |
| Microphone, camera, location | Core Audio's sessions, Media Foundation, and Windows' own record of uses |
| Screen time | Which window is in front, once a second |
| Sleep animations | A picture of the screen in memory, drawn anew from the time alone, which is why it can run backwards |

### The motion
Everything moves on springs, described by how long they seem to take and how much they bounce. The island opens with 0.42 s and 0.28, and closes with 0.26 s and no bounce. When Windows' animation effects are off, everything is simply there.

### What it costs
{Performance} shows it live. Dyna draws only while something is on the screen.

More: [why it is built this way](https://github.com/Shashwat-Gupta57/Dyna/blob/main/docs/ARCHITECTURE.md), and [every feature with its place in the code](https://github.com/Shashwat-Gupta57/Dyna/blob/main/docs/FEATURES.md).
