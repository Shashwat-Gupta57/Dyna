using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dyna.App.Phone;

/// <summary>What is dragged, as far as it can be sent.</summary>
enum Drag { Nothing, Files, Text }

/// <summary>
/// Notices that files are being dragged, in whatever file manager, or a picture in a browser, or text. While anything is dragged, Windows gives the mouse to a hidden
/// window of the program it comes from, whose class is always the same. Explorer drags only files. In other programs it may be
/// text or a link, so there a small invisible window is put under the mouse for a moment: Windows tells it what is being dragged.
/// Has to be asked regularly, on the window thread. Times are in milliseconds.
/// </summary>
sealed class DragWatch
{
    const string Dragging = "CLIPBRDWNDCLASS";
    const int NewThreads = 250 /* some programs start one for the drag */, MostAsked = 30 /* times */;

    bool wasDown, isExplorer;
    int program;
    int[] threads = [];
    long threadsRead;
    Drag? what; // null until it is known
    int asked;
    POINT mouse;
    readonly Lazy<Probe> probe;

    public DragWatch() => probe = new(() => new(found => what = found));

    /// <summary>Making the window takes a moment, which the first drag should not have to wait for.</summary>
    public void Prepare() => new WindowInteropHelper(probe.Value).EnsureHandle();

    public Drag Tick(long now)
    {
        bool down = GetAsyncKeyState(1) < 0;
        if (down && !wasDown) Begin();
        wasDown = down;
        if (!down || program == 0 || !IsDragging(now))
        {
            (what, asked) = (null, 0);
            HideProbe();
            return Drag.Nothing;
        }
        if (what is null)
        {
            if (isExplorer) what = Drag.Files;
            else
            {
                // Windows tells it only when the mouse moves. While it rests, nothing must be in the way: it may be about to drop.
                var before = mouse;
                GetCursorPos(out mouse);
                if (mouse.X == before.X && mouse.Y == before.Y) HideProbe();
                else if (++asked > MostAsked) what = Drag.Nothing; // it doesn't say, so it is left alone
                else probe.Value.ShowAtMouse();
            }
        }
        if (what is not null) HideProbe();
        return what ?? Drag.Nothing;
    }

    void HideProbe()
    {
        if (probe.IsValueCreated) probe.Value.Hide();
    }

    /// <summary>Which program the button went down in.</summary>
    void Begin()
    {
        GetCursorPos(out var at);
        var window = GetAncestor(WindowFromPoint(at), 2 /* root */);
        isExplorer = ClassOf(window) is "CabinetWClass" or "Progman" or "WorkerW";
        int thread = GetWindowThreadProcessId(window, out program);
        if (program == Environment.ProcessId) program = 0;
        (threads, threadsRead, what, asked, mouse) = ([thread], 0, null, 0, at);
    }

    bool IsDragging(long now)
    {
        if (threads.Any(HasDrag)) return true;
        // The one of the window first, which is enough for most. The others are read only while the button stays down.
        if (isExplorer || now - threadsRead < NewThreads) return false;
        bool first = threadsRead == 0;
        threadsRead = now;
        if (first) return false; // an ordinary click is over by the next time
        try
        {
            using var process = Process.GetProcessById(program);
            threads = [.. process.Threads.Cast<ProcessThread>().Select(t => t.Id)];
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { program = 0; } // it has ended
        return threads.Any(HasDrag);
    }

    static bool HasDrag(int thread)
    {
        var info = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(thread, ref info) && info.Capture != 0 && ClassOf(info.Capture) == Dragging;
    }

    static string ClassOf(nint window)
    {
        var name = new StringBuilder(64);
        GetClassNameW(window, name, name.Capacity);
        return name.ToString();
    }

    /// <summary>Nearly see-through, as wholly see-through windows are not asked. It takes nothing, and is gone as soon as it knows.</summary>
    sealed class Probe : Window
    {
        const int Side = 90; // pixels; the mouse moves on while it comes

        public Probe(Action<Drag> found)
        {
            (WindowStyle, ResizeMode, AllowsTransparency, ShowInTaskbar, ShowActivated, Topmost, AllowDrop) = (WindowStyle.None, ResizeMode.NoResize, true, false, false, true, true);
            (Title, Background, Focusable) = ("Dyna", new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), false);
            SourceInitialized += (_, _) => Desktop.NeverActivate(new WindowInteropHelper(this).Handle);
            void Look(object sender, DragEventArgs e)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                found(Dragged.HasFiles(e.Data) ? Drag.Files : Dragged.TextOf(e.Data) is not null ? Drag.Text : Drag.Nothing);
                Hide(); // at once, so that nobody can drop on it
            }
            PreviewDragEnter += Look;
            PreviewDragOver += Look;
        }

        public void ShowAtMouse()
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            GetCursorPos(out var at);
            SetWindowPos(handle, -1 /* topmost */, at.X - Side / 2, at.Y - Side / 2, Side, Side, 0x0010 /* no activate */);
            if (!IsVisible) Show();
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Size, Flags; public nint Active, Focus, Capture, Menu, Move, Caret; public RECT At; }

    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern bool GetCursorPos(out POINT at);
    [DllImport("user32")] static extern nint WindowFromPoint(POINT at);
    [DllImport("user32")] static extern nint GetAncestor(nint window, int which);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(int thread, ref GUITHREADINFO info);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int length);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, int flags);
}
