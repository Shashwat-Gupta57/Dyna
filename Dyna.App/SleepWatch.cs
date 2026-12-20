using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace Dyna.App;

/// <summary>
/// Takes over when somebody chooses Sleep in the Start menu, in the menu of Win+X, or in the window that Alt+F4 opens on the desktop.
/// Windows has no way to hold up a sleep that has begun, so the click or key is caught before. The mouse and the keys are only watched
/// while one of these is open, on a thread of its own, so nothing else gets slower.
/// </summary>
sealed class SleepWatch
{
    enum Place { None, Menu, ShutdownWindow }

    const int Choice = 2001, Ok = 1, Cancel = 2; // in the shutdown window
    static readonly string[] menus = ["StartMenuExperienceHost", "SearchHost", "ShellExperienceHost", "ShellHost"], ordinary = ["CabinetWClass", "Progman", "WorkerW", "#32770"];

    readonly Action sleep;
    readonly Func<bool> isOn;
    readonly Func<string, bool> isExplorer;
    readonly Hook onMouse, onKey;
    readonly WinEvent onFront;
    nint mouse, keys, window;
    Place place;
    bool swallowsButton;
    int swallowsKey;

    /// <param name="sleep">Called on any thread.</param>
    /// <param name="isExplorer">Given the name of a program. Another one in tests.</param>
    public SleepWatch(Action sleep, Func<bool> isOn, Func<string, bool>? isExplorer = null)
    {
        (this.sleep, this.isOn, this.isExplorer) = (sleep, isOn, isExplorer ?? (name => name.Equals("explorer", StringComparison.OrdinalIgnoreCase)));
        (onMouse, onKey, onFront) = (Mouse, Key, (_, _, front, _, _, _, _) => Look(front));
    }

    /// <summary>Windows calls it, which .NET doesn't see. Without this it would be cleaned up, and the next call would end Dyna (seen on 2026-12-21).</summary>
    static readonly List<SleepWatch> alive = [];

    public void Start()
    {
        alive.Add(this);
        new Thread(Watch) { IsBackground = true, Name = "Sleep watch" }.Start();
    }

    void Watch()
    {
        SetWinEventHook(3 /* another window is in front */, 3, 0, onFront, 0, 0, 0);
        Look(GetForegroundWindow());
        while (GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(ref message);
    }

    /// <summary>It is ready to catch a click.</summary>
    internal bool IsWatching => place != Place.None;

    void Look(nint front)
    {
        (window, place) = (front, isOn() ? PlaceOf(front) : Place.None);
        if (place == Place.Menu) Task.Run(() => Ask(() => AutomationElement.FocusedElement)); // the first question takes too long for a click
        if (place == Place.None == (mouse == 0)) return;
        if (place == Place.None)
        {
            UnhookWindowsHookEx(mouse);
            UnhookWindowsHookEx(keys);
            (mouse, keys) = (0, 0);
        }
        else (mouse, keys) = (SetWindowsHookExW(14, onMouse, GetModuleHandleW(0), 0), SetWindowsHookExW(13, onKey, GetModuleHandleW(0), 0));
    }

    Place PlaceOf(nint front)
    {
        GetWindowThreadProcessId(front, out int id);
        if (front == 0 || Desktop.ProgramOf(id) is not { } program) return Place.None;
        var name = Path.GetFileNameWithoutExtension(program);
        if (menus.Contains(name)) return Place.Menu;
        if (!isExplorer(name)) return Place.None;
        var type = ClassOf(front);
        return type == "#32770" ? ClassOf(GetDlgItem(front, Choice)) == "ComboBox" && GetDlgItem(front, Ok) != 0 ? Place.ShutdownWindow : Place.None
            : ordinary.Contains(type) ? Place.None : Place.Menu;
    }

    nint Mouse(int code, nint message, nint data)
    {
        if (code >= 0 && message is 0x0201 /* down */ && IsSleepAt(Marshal.PtrToStructure<POINT>(data)))
        {
            swallowsButton = true;
            Take();
            return 1;
        }
        if (code >= 0 && message is 0x0202 /* up */ && swallowsButton)
        {
            swallowsButton = false;
            return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    nint Key(int code, nint message, nint data)
    {
        int key = code >= 0 ? Marshal.ReadInt32(data) : 0;
        if (key is 0x0D or 0x20 && message is 0x0100 or 0x0104 /* down */)
        {
            if (swallowsKey == key) return 1; // held down
            if (IsSleepChosen(key == 0x20))
            {
                swallowsKey = key;
                Take();
                return 1;
            }
        }
        if (key != 0 && key == swallowsKey && message is 0x0101 or 0x0105 /* up */)
        {
            swallowsKey = 0;
            return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    internal bool IsSleepAt(POINT at) => place switch
    {
        Place.ShutdownWindow => WindowFromPoint(at) == GetDlgItem(window, Ok) && TextOf(GetDlgItem(window, Choice)) == Word,
        Place.Menu => Ask(() => EntryAt(at)),
        _ => false,
    };

    /// <summary>
    /// The entry of a menu there. Asked for what is at a point, Windows looks through the Start menu and names the window behind it
    /// (seen on 2026-12-21), so the window is asked for its entries instead.
    /// </summary>
    static AutomationElement? EntryAt(POINT at)
    {
        nint there = WindowFromPoint(at);
        return there == 0 ? null : AutomationElement.FromHandle(there).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem))
            .Cast<AutomationElement>().FirstOrDefault(e => e.Current.BoundingRectangle.Contains(at.X, at.Y));
    }

    /// <summary>With the keys.</summary>
    bool IsSleepChosen(bool bySpace)
    {
        if (place == Place.Menu) return Ask(() => AutomationElement.FocusedElement);
        if (place != Place.ShutdownWindow || TextOf(GetDlgItem(window, Choice)) != Word) return false;
        var info = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() };
        GetGUIThreadInfo(GetWindowThreadProcessId(window, out _), ref info);
        int focus = info.Focus == 0 ? 0 : GetDlgCtrlID(info.Focus);
        return bySpace ? focus == Ok : focus is Ok or Choice;
    }

    /// <summary>Whether this is an entry for sleeping. Windows doesn't let a hook ask itself, and waits only a moment for it.</summary>
    static bool Ask(Func<AutomationElement?> find)
    {
        var answer = Task.Run(() =>
        {
            try
            {
                var at = find();
                for (int i = 0; i < 3 && at is not null; i++, at = TreeWalker.ControlViewWalker.GetParent(at))
                    if (at.Current.ControlType == ControlType.MenuItem) return Plain(at.Current.Name) == Word;
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { } // it has just closed
            return false;
        });
        return answer.Wait(250) && answer.Result;
    }

    void Take()
    {
        var (from, at) = (window, place);
        Task.Run(async () =>
        {
            if (at == Place.ShutdownWindow) PostMessageW(from, 0x0010 /* close */, 0, 0);
            else
                for (int i = 0; i < 2; i++) // first the small menu, then the large one
                {
                    keybd_event(0x1B, 0, 0, 0);
                    keybd_event(0x1B, 0, 2, 0);
                    await Task.Delay(60);
                }
            await Task.Delay(280); // it must not be in the picture
            sleep();
        });
    }

    /// <summary>What Windows calls it in its language, from where its shutdown window has it.</summary>
    internal static string Word { get; } = ReadWord();

    static string ReadWord()
    {
        var text = new StringBuilder(80);
        nint library = LoadLibraryExW(Path.Combine(Environment.SystemDirectory, "shutdownux.dll"), 0, 0x22 /* only its texts */);
        return library != 0 && LoadStringW(library, 3019, text, text.Capacity) > 0 ? Plain(text.ToString()) : "Sleep";
    }

    static string Plain(string text) => text.Replace("&", "").Trim();

    static string TextOf(nint control)
    {
        var text = new StringBuilder(200);
        return SendMessageTimeoutW(control, 0x000D /* its text */, text.Capacity, text, 2 /* not if it hangs */, 200, out _) == 0 ? "" : Plain(text.ToString());
    }

    static string ClassOf(nint window)
    {
        var name = new StringBuilder(64);
        GetClassNameW(window, name, name.Capacity);
        return name.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint Window; public uint Message; public nint W, L; public uint Time; public POINT At; }
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Size, Flags; public nint Active, Focus, Capture, Menu, Move, Caret; public Desktop.RECT At; }
    delegate nint Hook(int code, nint message, nint data);
    delegate void WinEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time);

    [DllImport("user32")] static extern nint SetWinEventHook(uint from, uint to, nint module, WinEvent call, int process, int thread, uint flags);
    [DllImport("user32")] static extern nint SetWindowsHookExW(int kind, Hook call, nint module, int thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32")] static extern int GetMessageW(out MSG message, nint window, uint from, uint to);
    [DllImport("user32")] static extern nint DispatchMessageW(ref MSG message);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(int thread, ref GUITHREADINFO info);
    [DllImport("user32")] static extern nint WindowFromPoint(POINT at);
    [DllImport("user32")] static extern nint GetDlgItem(nint dialog, int id);
    [DllImport("user32")] static extern int GetDlgCtrlID(nint control);
    [DllImport("user32")] static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeoutW(nint window, uint message, nint w, StringBuilder l, uint flags, uint wait, out nint result);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int LoadStringW(nint library, uint id, StringBuilder text, int length);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint LoadLibraryExW(string path, nint file, uint flags);
    [DllImport("kernel32")] static extern nint GetModuleHandleW(nint name);
}
