using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>Monitors, the mouse and window order. Everything is in physical pixels.</summary>
static class Desktop
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public readonly record struct Monitor(RECT Bounds, RECT Work);

    public static (int X, int Y) Mouse()
    {
        GetCursorPos(out var p); // fails on the lock screen, which leaves 0, 0
        return (p.X, p.Y);
    }

    public static bool MouseButtonDown => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

    public static bool VolumeUpPressed => (GetAsyncKeyState(0xAF) & 0x8001) != 0; // now, or since it was last asked

    public static Monitor MonitorAt((int X, int Y) point)
    {
        nint handle = MonitorFromPoint(new() { X = point.X, Y = point.Y }, 2 /* nearest */);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(handle, ref info);
        return new(info.Bounds, info.Work);
    }

    /// <summary>
    /// A full-screen app, game or presentation is in front, or the screen is locked.
    /// Not Snipper's capture screen: Dyna stays where it is, to be captured.
    /// </summary>
    public static bool DoNotDisturb => SHQueryUserNotificationState(out int state) == 0 && state is >= 1 and <= 4 && !IsSnipper(GetForegroundWindow());

    /// <summary>
    /// The app in front is one to open islands over when the mouse asks for them: a film or a page in full screen. Not the lock screen, and not a game that has the
    /// screen for itself, which could be minimised by that. Games that don't take it mostly hide the mouse.
    /// </summary>
    public static bool LetsIslandsIn
    {
        get
        {
            var cursor = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };
            return SHQueryUserNotificationState(out int state) == 0 && MayOpenOver(state, GetCursorInfo(ref cursor) && (cursor.Flags & 1 /* showing */) != 0);
        }
    }

    internal static bool MayOpenOver(int state, bool hasMouse) => hasMouse && state is (2 /* full screen */ or 4 /* presentation */);

    [StructLayout(LayoutKind.Sequential)]
    struct CURSORINFO { public int Size, Flags; public nint Cursor; public POINT At; }

    [DllImport("user32")] static extern bool GetCursorInfo(ref CURSORINFO cursor);

    static bool IsSnipper(nint window)
    {
        var title = new StringBuilder(16);
        GetWindowTextW(window, title, title.Capacity);
        return title.ToString().StartsWith("Snipper");
    }

    /// <summary>Clicking the island leaves the keyboard where it is. It isn't listed in Alt+Tab either.</summary>
    public static void NeverActivate(nint window) =>
        SetWindowLongW(window, -20 /* extended style */, GetWindowLongW(window, -20) | 0x08000000 /* no activate */ | 0x80 /* tool window */);

    /// <summary>At this edge, but not over the taskbar.</summary>
    public static void PlaceAt(nint window, Monitor monitor, Edge edge)
    {
        GetWindowRect(window, out var r);
        int x = edge == Edge.Right ? monitor.Work.Right - (r.Right - r.Left) : monitor.Work.Left, y = edge == Edge.Bottom ? monitor.Work.Bottom - (r.Bottom - r.Top) : monitor.Work.Top;
        SetWindowPos(window, LowestOfSnipper() ?? -1 /* topmost */, x, y, 0, 0, 0x0011 /* keep size, no activate */);
    }

    /// <summary>Windows lets a program do this only in some moments. One that shares its input with the window in front always may.</summary>
    public static void GiveFocus(nint window)
    {
        if (window == 0 || SetForegroundWindow(window) && GetForegroundWindow() == window) return;
        int here = GetCurrentThreadId(), front = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        if (front == 0 || front == here || !AttachThreadInput(here, front, true)) return;
        SetForegroundWindow(window);
        AttachThreadInput(here, front, false);
    }

    /// <summary>All of this place, above everything.</summary>
    public static void Cover(nint window, Area place) => SetWindowPos(window, -1 /* topmost */, place.X, place.Y, place.Width, place.Height, 0);

    static bool IsTopmost(nint window) => (GetWindowLongW(window, -20) & 0x8) != 0;

    /// <summary>A normal window is above it. Windows sometimes lets topmost ones sink, although they keep their mark (seen on 2026-12-20, also with one of the Explorer).</summary>
    internal static bool IsBuried(nint window)
    {
        bool buried = false;
        EnumWindows((above, _) => above != window && !(buried = IsWindowVisible(above) && !IsTopmost(above)), 0); // from the top down
        return buried;
    }

    public static void KeepOnTop(nint window)
    {
        if (IsBuried(window)) SetWindowPos(window, LowestOfSnipper() ?? -1 /* topmost */, 0, 0, 0, 0, 0x0013 /* keep place and size, no activate */);
    }

    /// <summary>In percent, rounded up, so that it is 100 when nearly nothing is left.</summary>
    public static int MemoryUsed
    {
        get
        {
            var about = new MEMORYSTATUSEX { Size = Marshal.SizeOf<MEMORYSTATUSEX>() };
            return GlobalMemoryStatusEx(ref about) && about.Total > 0 ? (int)Math.Ceiling(100.0 * (about.Total - about.Free) / about.Total) : 0;
        }
    }

    struct MEMORYSTATUSEX
    {
        public int Size, Load;
        public ulong Total, Free, TotalPaged, FreePaged, TotalVirtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX about);

    /// <summary>After it comes what is above every normal window, but below the taskbar, the islands and all else that stays on top.</summary>
    /// <param name="but">These don't count.</param>
    public static nint LowestTopmost(IReadOnlyCollection<nint> but)
    {
        nint lowest = -1; // topmost
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || but.Contains(window)) return true;
            if (!IsTopmost(window)) return false;
            lowest = window;
            return true;
        }, 0);
        return lowest;
    }

    /// <summary>Snipper stays above Dyna, so that it can capture it. One that has sunk itself doesn't count.</summary>
    static nint? LowestOfSnipper()
    {
        nint? lowest = null;
        EnumWindows((window, _) => // from the top down
        {
            if (!IsWindowVisible(window)) return true;
            if (!IsTopmost(window)) return false;
            if (IsSnipper(window)) lowest = window;
            return true;
        }, 0);
        return lowest;
    }

    /// <summary>
    /// By its owner and shape, because its title is translated. It is always as wide as a notification, also when it is closed.
    /// Windows' notification center looks the same, but starts at the top of the screen. Dyna before 0.13 hid it too, so it is given back.
    /// </summary>
    public static nint FindNotificationBox()
    {
        nint box = 0;
        for (nint window = 0; (window = FindWindowExW(0, window, "Windows.UI.Core.CoreWindow", null)) != 0;)
        {
            GetWindowRect(window, out var r);
            if (r.Right - r.Left is <= 250 or >= 1600 || Path.GetFileName(ProgramOf(window)) != "ShellExperienceHost.exe") continue;
            var screen = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfoW(MonitorFromPoint(new() { X = r.Left, Y = r.Top }, 2 /* nearest */), ref screen);
            if (r.Top > screen.Bounds.Top) box = window;
            else HideBox(window, false);
        }
        return box;
    }

    /// <summary>Windows keeps the box around and only cloaks it.</summary>
    public static bool IsBoxShown(nint box) => DwmGetWindowAttribute(box, 14 /* cloaked */, out int cloaked, sizeof(int)) == 0 && cloaked == 0;

    const int Hidden = 0x80000 /* layered */ | 0x20 /* transparent to the mouse */;

    public static bool IsBoxHidden(nint box) => (GetWindowLongW(box, -20) & Hidden) == Hidden;

    /// <summary>See-through and letting clicks through. The notifications themselves are not affected.</summary>
    public static void HideBox(nint box, bool hide)
    {
        int style = GetWindowLongW(box, -20);
        if (box == 0 || (style & Hidden) == Hidden == hide) return;
        if (!hide) SetLayeredWindowAttributes(box, 0, 255, 2 /* alpha */);
        SetWindowLongW(box, -20, hide ? style | Hidden : style & ~Hidden);
        if (hide) SetLayeredWindowAttributes(box, 0, 0, 2);
    }

    /// <summary>Also when it is hidden in the notification area.</summary>
    public static (nint Window, string Title, int Process)? FindVlc()
    {
        (nint, string, int)? found = null;
        var text = new StringBuilder(512);
        EnumWindows((window, _) =>
        {
            GetClassNameW(window, text, text.Capacity);
            if (!text.ToString().StartsWith("Qt")) return true;
            GetWindowTextW(window, text, text.Capacity);
            var title = text.ToString();
            if (!title.Contains("VLC") || Path.GetFileName(ProgramOf(window))?.Equals("vlc.exe", StringComparison.OrdinalIgnoreCase) != true) return true;
            GetWindowThreadProcessId(window, out int process);
            found = (window, title, process);
            return false;
        }, 0);
        return found;
    }

    public static string? ProgramOf(nint window)
    {
        GetWindowThreadProcessId(window, out int id);
        return ProgramOf(id);
    }

    public static string? ProgramOf(int process) => Look(process).Program;

    /// <summary>The window people work in, and its title.</summary>
    public static (nint Window, string Title) Front()
    {
        nint window = GetForegroundWindow();
        var title = new StringBuilder(512);
        GetWindowTextW(window, title, title.Capacity);
        return (window, title.ToString());
    }

    /// <summary>Those people know as open windows.</summary>
    /// <param name="isKnown">Was one before. It still is when it is only on another virtual desktop.</param>
    public static List<nint> Windows(Func<nint, bool> isKnown)
    {
        var found = new List<nint>();
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindow(window, 4 /* owner */) == 0 && (GetWindowLongW(window, -20) & 0x80 /* tool window */) == 0 && GetWindowTextLengthW(window) > 0 && (isKnown(window) || IsBoxShown(window))) found.Add(window);
            return true;
        }, 0);
        return found;
    }

    /// <summary>As it is seen, without its shadow. Null when it is minimised or on another virtual desktop.</summary>
    public static Area? PlaceOf(nint window) =>
        !IsIconic(window) && IsBoxShown(window) && DwmGetWindowAttribute(window, 9 /* extended frame bounds */, out RECT r, Marshal.SizeOf<RECT>()) == 0 && r.Right > r.Left && r.Bottom > r.Top
            ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

    static (nint Window, bool IsStart) front;

    /// <summary>The Start menu, or the search it opens with, if it is open: then it has the keyboard. 0 otherwise.</summary>
    public static nint StartMenu()
    {
        nint window = GetForegroundWindow();
        if (window != front.Window) // the program is only looked up when another window is in front
        {
            GetWindowThreadProcessId(window, out int process);
            front = (window, IsStart(ProgramOf(process)));
        }
        return front.IsStart ? window : 0;
    }

    internal static bool IsStart(string? program) => Path.GetFileNameWithoutExtension(program) is { } name
        && (name.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) || name.Equals("SearchHost", StringComparison.OrdinalIgnoreCase));

    /// <summary>Only the desktop is seen on this monitor: every window is minimised, closed or elsewhere.</summary>
    public static bool IsBare(Monitor monitor)
    {
        return !Windows(_ => false).Any(window =>
        {
            if (PlaceOf(window) is not { } at || !Meets(at, monitor.Bounds)) return false;
            return !IsOverlay(window);
        });
    }

    /// <summary>Not a window of an app: overlays that let the mouse through or can't be used, such as those of graphics drivers, the Start menu, search, and Alt+Tab.</summary>
    public static bool IsOverlay(nint window)
    {
        if ((GetWindowLongW(window, -20) & (0x20 | 0x08000000)) != 0) return true;
        var type = new StringBuilder(64);
        GetClassNameW(window, type, type.Capacity);
        return type.ToString() is "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow";
    }

    public static int ProcessOf(nint window)
    {
        GetWindowThreadProcessId(window, out int process);
        return process;
    }

    public static string TitleOf(nint window)
    {
        var title = new StringBuilder(512);
        GetWindowTextW(window, title, title.Capacity);
        return title.ToString();
    }

    /// <summary>The app user model ID a window has been given. Browsers and the frames of Store apps have one.</summary>
    public static string? AppOfWindow(nint window)
    {
        var kind = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref kind, out var store) != 0) return null;
        var key = new PROPERTYKEY { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 /* app user model ID */ };
        if (store.GetValue(ref key, out var value) != 0) return null;
        try { return value.Type == 31 /* text */ ? Marshal.PtrToStringUni(value.Value) : null; }
        finally { PropVariantClear(ref value); }
    }

    /// <summary>The app user model ID of a packaged app. Null for all others.</summary>
    public static string? AppOfProcess(int id)
    {
        nint process = OpenProcess(0x1000 /* limited information */, false, id);
        if (process == 0) return null;
        var app = new StringBuilder(256);
        int length = app.Capacity;
        bool has = GetApplicationUserModelId(process, ref length, app) == 0;
        CloseHandle(process);
        return has ? app.ToString() : null;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    struct PROPERTYKEY { public Guid Format; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT { public ushort Type, A, B, C; public nint Value, More; }

    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(nint window, ref Guid kind, out IPropertyStore store);
    [DllImport("ole32")] static extern int PropVariantClear(ref PROPVARIANT value);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);

    /// <summary>More than the few pixels a maximised window reaches over to the next monitor.</summary>
    internal static bool Meets(Area window, RECT screen) =>
        Math.Min(window.X + window.Width, screen.Right) - Math.Max(window.X, screen.Left) > 16 && Math.Min(window.Y + window.Height, screen.Bottom) - Math.Max(window.Y, screen.Top) > 16;

    /// <summary>The window a dialog belongs to, or itself.</summary>
    public static nint OwnerWindow(nint window) => GetAncestor(window, 3 /* root owner */);

    /// <summary>All monitors.</summary>
    public static List<Area> Screens()
    {
        var found = new List<Area>();
        EnumDisplayMonitors(0, 0, (nint _, nint _, ref RECT r, nint _) =>
        {
            found.Add(new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            return true;
        }, 0);
        return found;
    }

    /// <summary>Of the Explorer, and not its desktop or taskbar.</summary>
    public static bool IsFolder(nint window)
    {
        var type = new StringBuilder(32);
        GetClassNameW(window, type, type.Capacity);
        return type.ToString() == "CabinetWClass";
    }

    /// <summary>Apps from the Store are shown in a window of Windows, with their own inside.</summary>
    public static string? ProgramInFront(nint window)
    {
        GetWindowThreadProcessId(window, out int id);
        var program = OwnerOf(id);
        if (program?.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) != true) return program;
        nint inside = FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null);
        return inside == 0 ? null : ProgramOf(inside);
    }

    /// <summary>When a key or the mouse was touched, in a time of Windows' own.</summary>
    public static uint LastInput
    {
        get
        {
            var last = new LASTINPUT { Size = Marshal.SizeOf<LASTINPUT>() };
            return GetLastInputInfo(ref last) ? last.Time : 0;
        }
    }

    /// <summary>Of the monitor there, 1 for 100%.</summary>
    public static double ScaleAt(Area screen) =>
        GetDpiForMonitor(MonitorFromPoint(new() { X = screen.X + screen.Width / 2, Y = screen.Y + screen.Height / 2 }, 2 /* nearest */), 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;

    /// <summary>In milliseconds, since a key or the mouse was touched.</summary>
    public static uint IdleFor
    {
        get
        {
            var last = new LASTINPUT { Size = Marshal.SizeOf<LASTINPUT>() };
            return GetLastInputInfo(ref last) ? (uint)Environment.TickCount - last.Time : 0;
        }
    }

    /// <summary>An app has asked for it, as players do during a film.</summary>
    public static bool IsScreenKeptOn => CallNtPowerInformation(16 /* execution state */, 0, 0, out uint state, sizeof(uint)) == 0 && (state & 2) != 0;

    /// <summary>More exact than Windows' percentage. Null without a battery.</summary>
    public static (double Percent, bool PluggedIn)? Battery() =>
        CallNtPowerInformation(5 /* battery state */, 0, 0, out BATTERY b, Marshal.SizeOf<BATTERY>()) == 0 && b.Present != 0 && b.Full > 0
            ? (Math.Clamp(100.0 * b.Remaining / b.Full, 0, 100), b.PluggedIn != 0) : null;

    /// <summary>The app a process belongs to. Pages inside an app run in Edge's WebView2, which the app has started.</summary>
    public static string? OwnerOf(int process)
    {
        for (int i = 0; i < 5; i++)
        {
            var (program, startedBy) = Look(process);
            if (program is null || !program.EndsWith(@"\msedgewebview2.exe", StringComparison.OrdinalIgnoreCase) || startedBy == 0) return program;
            process = startedBy;
        }
        return null;
    }

    static (string? Program, int StartedBy) Look(int id)
    {
        nint process = OpenProcess(0x1000 /* limited information */, false, id);
        if (process == 0) return default;
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        bool read = QueryFullProcessImageNameW(process, 0, path, ref length);
        var info = new nint[6];
        bool known = NtQueryInformationProcess(process, 0, info, nint.Size * info.Length, out _) == 0;
        CloseHandle(process);
        return (read ? path.ToString() : null, known ? (int)info[5] : 0);
    }

    /// <summary>The program that started the one at the other end. Some browsers put a command prompt in between.</summary>
    public static string? StarterOf(NamedPipeServerStream pipe)
    {
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int id)) return null;
        for (int i = 0; i < 3; i++)
        {
            id = Look(id).StartedBy;
            if (id == 0 || Look(id).Program is not { } program) return null;
            if (!Path.GetFileName(program).Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)) return program;
        }
        return null;
    }

    /// <summary>As in the Start menu.</summary>
    /// <param name="app">Its application user model ID.</param>
    public static BitmapSource? IconOf(string app)
    {
        var kind = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + app, 0, ref kind, out var item) != 0) return null;
        if (((IShellItemImageFactory)item).GetImage(new() { X = 64, Y = 64 }, 4 /* icon only */, out nint bitmap) != 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { DeleteObject(bitmap); }
    }

    /// <summary>Without the empty room around it, which takes most of the logo of some apps.</summary>
    public static BitmapSource? Trim(BitmapSource? logo)
    {
        if (logo is null) return null;
        var image = new FormatConvertedBitmap(logo, PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight;
        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] > 24)
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        if (right < left || left == 0 && top == 0 && right == width - 1 && bottom == height - 1) return logo;
        var trimmed = new CroppedBitmap(image, new(left, top, right - left + 1, bottom - top + 1));
        trimmed.Freeze();
        return trimmed;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(POINT size, int flags, out nint bitmap);
    }

    /// <param name="key">11 next, 12 previous, 14 play or pause.</param>
    /// <remarks>Not posted: VLC 3.0.24 writes its answer to where a posted message has none, and crashes. This doesn't wait either.</remarks>
    public static void SendMediaKey(nint window, int key) => SendNotifyMessageW(window, 0x0319 /* WM_APPCOMMAND */, window, key << 16);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO { public int Size; public RECT Bounds, Work; public int Flags; }

    [StructLayout(LayoutKind.Sequential)]
    struct LASTINPUT { public int Size; public uint Time; }

    [StructLayout(LayoutKind.Sequential)]
    struct BATTERY { public byte PluggedIn, Present, Charging, Discharging; public int Unused; public uint Full, Remaining, Rate, Time, Warning, Low; }

    delegate bool WindowProc(nint window, nint data);
    delegate bool MonitorProc(nint monitor, nint context, ref RECT bounds, nint data);

    [DllImport("user32")] static extern bool GetLastInputInfo(ref LASTINPUT last);
    [DllImport("shcore")] static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("powrprof")] static extern int CallNtPowerInformation(int what, nint input, int inputSize, out uint value, int size);
    [DllImport("powrprof")] static extern int CallNtPowerInformation(int what, nint input, int inputSize, out BATTERY value, int size);
    [DllImport("user32")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern nint MonitorFromPoint(POINT p, int otherwise);
    [DllImport("user32")] static extern bool GetMonitorInfoW(nint monitor, ref MONITORINFO info);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, nint context, ref Guid kind, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("gdi32")] static extern bool DeleteObject(nint item);
    [DllImport("shell32")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern bool AttachThreadInput(int thread, int to, bool attach);
    [DllImport("kernel32")] static extern int GetCurrentThreadId();
    [DllImport("user32")] static extern bool EnumWindows(WindowProc proc, nint data);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern nint GetWindow(nint window, int which);
    [DllImport("user32")] static extern nint GetAncestor(nint window, int which);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint context, nint clip, MonitorProc proc, nint data);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attribute, out RECT value, int size);
    [DllImport("user32")] static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder s, int max);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string type, string? title);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder s, int max);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool SendNotifyMessageW(nint window, int message, nint w, nint l);
    [DllImport("kernel32")] static extern nint OpenProcess(int access, bool inherit, int process);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder path, ref int length);
    [DllImport("kernel32")] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out int process);
    /// <summary>
    /// The memory a process holds for itself in RAM, as Task Manager shows it. Not its private bytes, which also count what is only reserved: 965 MB
    /// for the background WhatsApp where 410 were held (2026-12-24). Private bytes on a Windows that doesn't tell (before late 2023).
    /// </summary>
    public static long MemoryOf(System.Diagnostics.Process process)
    {
        nint handle = OpenProcess(0x1000 /* limited information */, false, process.Id);
        var counters = new MEMORY_COUNTERS { Size = Marshal.SizeOf<MEMORY_COUNTERS>() };
        bool told = handle != 0 && K32GetProcessMemoryInfo(handle, ref counters, counters.Size);
        if (handle != 0) CloseHandle(handle);
        return told && counters.PrivateInRam > 0 ? counters.PrivateInRam : process.PrivateMemorySize64;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORY_COUNTERS
    {
        public int Size, Faults;
        public nint PeakInRam, InRam, PeakPaged, Paged, PeakNonPaged, NonPaged, PageFile, PeakPageFile, Private, PrivateInRam;
        public ulong Shared;
    }
    [DllImport("kernel32")] static extern bool K32GetProcessMemoryInfo(nint process, ref MEMORY_COUNTERS counters, int size);

    /// <summary>The memory (<see cref="MemoryOf"/>) and processor time of a process and of all it started, and what they started. Those that are gone are left out.</summary>
    public static (long Bytes, TimeSpan Processor) UsageOfTree(int root)
    {
        var parents = new Dictionary<int, int>();
        nint snapshot = CreateToolhelp32Snapshot(2 /* processes */, 0);
        if (snapshot == -1) return default;
        try
        {
            var entry = new PROCESSENTRY32 { Size = Marshal.SizeOf<PROCESSENTRY32>() };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry)) parents[entry.Process] = entry.Parent;
        }
        finally { CloseHandle(snapshot); }
        var tree = new HashSet<int> { root };
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var (child, parent) in parents) if (tree.Contains(parent) && tree.Add(child)) grew = true;
        }
        long bytes = 0;
        var time = TimeSpan.Zero;
        foreach (int id in tree)
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(id);
                (bytes, time) = (bytes + MemoryOf(process), time + process.TotalProcessorTime);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // gone, or not ours to look at
        return (bytes, time);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32 { public int Size, Usage, Process; public nint Heap; public int Module, Threads, Parent, Priority, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; }
    [DllImport("kernel32", SetLastError = true)] static extern nint CreateToolhelp32Snapshot(uint flags, int process);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint snapshot, ref PROCESSENTRY32 entry);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint snapshot, ref PROCESSENTRY32 entry);
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(nint process, int what, nint[] info, int size, out int used);
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out RECT r);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
