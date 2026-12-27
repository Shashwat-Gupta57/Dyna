using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Dyna.Extensions;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>
/// Hears of the power button and the sleep button from Dyna's helper service (Dyna.Power/ButtonService.cs). The service takes the button from Windows only while
/// this is connected, and this is connected only while somebody works at the PC: not on the lock screen, and not while the screen is off,
/// so that the button wakes the PC as always.
/// </summary>
sealed class PowerButton
{
    const string Service = "DynaButton", Pipe = "Dyna.Button";
    const int AfterWaking = 1500, Again = 5000, KeyId = 1;

    readonly Action pressed;
    readonly Told told, lid;
    volatile NamedPipeClientStream? link;
    volatile bool isLocked, isOff;
    long litSince, next;
    bool hasKey;

    /// <param name="pressed">Called on any thread, and has to come back, or Windows gets the button again.</param>
    public PowerButton(Action pressed)
    {
        this.pressed = pressed;
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect) isLocked = true;
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect) (isLocked, litSince) = (false, Environment.TickCount64);
            if (isLocked) Release();
        };
        ComponentDispatcher.ThreadFilterMessage += (ref MSG message, ref bool handled) =>
        {
            if (message.message != 0x0312 /* hot key */ || message.hwnd != 0 || message.wParam != KeyId) return;
            handled = true;
            pressed();
        };
        told = (_, _, setting) =>
        {
            isOff = Marshal.ReadInt32(setting, 20) == 0; // after the number of the setting and the length
            if (isOff) Release();
            else litSince = Environment.TickCount64;
            ScreenChanged?.Invoke(!isOff);
            return 0;
        };
        lid = (_, _, setting) =>
        {
            if (Marshal.ReadInt32(setting, 20) == 0) LidClosed?.Invoke();
            return 0;
        };
        Listen(new("6fe69556-704a-47a0-8f24-c28d936fda47"), told);
        Listen(new("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3"), lid);

        static void Listen(Guid setting, Told call)
        {
            var how = new Callback { Call = Marshal.GetFunctionPointerForDelegate(call) };
            _ = PowerSettingRegisterNotification(ref setting, 2 /* a callback */, ref how, out _);
        }
    }

    /// <summary>The screen went off (false) or came on (true), for whatever reason. Raised on any thread.</summary>
    public static event Action<bool>? ScreenChanged;

    /// <summary>A laptop was closed, or is closed at the start. Raised on any thread, before Windows puts it to sleep.</summary>
    public static event Action? LidClosed;

    /// <summary>The service is there.</summary>
    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{Service}");
            return key is not null;
        }
    }

    /// <summary>Has to be asked regularly, on the thread it was made on.</summary>
    public void Tick(long now, bool isWanted)
    {
        bool wanted = isWanted && !isLocked && !isOff && now - litSince > AfterWaking;
        if (!wanted) Release();
        // Some keyboards send a key for sleeping. While the button is taken, Windows leaves that one to Dyna too.
        if (link is not null != hasKey)
        {
            if (hasKey) UnregisterHotKey(0, KeyId);
            hasKey = !hasKey && RegisterHotKey(0, KeyId, 0x4000 /* once */, 0x5F /* sleep */);
        }
        if (!wanted) return;
        if (link is null && now >= next)
        {
            next = now + Again;
            if (!IsInstalled) return;
            var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            link = pipe;
            Task.Run(() => Listen(pipe));
        }
    }

    void Listen(NamedPipeClientStream pipe)
    {
        try
        {
            PowerHelper.Start(Service);
            pipe.Connect(4000);
            while (link == pipe && pipe.ReadByte() >= 0)
            {
                if (link != pipe) break;
                pressed();
                pipe.WriteByte(1);
            }
        }
        catch (Exception e) when (e is IOException or TimeoutException or ObjectDisposedException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException) { } // the service has ended, or it was let go
        pipe.Dispose();
        Interlocked.CompareExchange(ref link, null, pipe);
    }

    /// <summary>Windows has its button back.</summary>
    public void Release() => Interlocked.Exchange(ref link, null)?.Dispose();

    delegate int Told(nint context, uint what, nint setting);
    struct Callback { public nint Call, Context; }
    [DllImport("user32")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("powrprof")] static extern uint PowerSettingRegisterNotification(ref Guid setting, uint kind, ref Callback how, out nint registration);
}
