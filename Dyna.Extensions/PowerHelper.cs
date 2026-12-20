using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Dyna.Extensions;

/// <summary>
/// The side of Dyna's helper service (Dyna.Power) that everyone may use. Some brands let only administrators switch the mode.
/// The service does that, and takes nothing but the name of a mode. Windows starts it when it is asked, and it ends by itself.
/// </summary>
public static class PowerHelper
{
    public const string Service = "DynaPower", Pipe = "Dyna.Power", Key = @"SOFTWARE\Dyna\Power";

    /// <summary>What it found when it was installed, from quiet to strong. Null when it isn't installed.</summary>
    public static IReadOnlyList<string>? Modes
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(Key);
            return key?.GetValue("Modes") is string { Length: > 0 } modes ? modes.Split(',') : null;
        }
    }

    public static string? Current() => Ask("current") is { Length: > 0 } mode ? mode : null;

    public static void Set(string mode) => Ask("set " + mode);

    static string? Ask(string question)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut);
                pipe.Connect(attempt == 0 ? 150 : 5000);
                using var reader = new StreamReader(pipe, Encoding.ASCII, false, 256, leaveOpen: true);
                pipe.Write(Encoding.ASCII.GetBytes(question + "\n"));
                return reader.ReadLine();
            }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
            {
                if (attempt > 0 || !Start(Service)) return null;
            }
        }
    }

    /// <summary>Starts one of Dyna's services, which everyone may. False when it isn't installed.</summary>
    public static bool Start(string name)
    {
        nint manager = OpenSCManagerW(null, null, 1 /* connect */);
        nint service = OpenServiceW(manager, name, 0x10 /* start */);
        bool started = service != 0 && (StartServiceW(service, 0, 0) || Marshal.GetLastPInvokeError() == 1056 /* runs already */);
        CloseServiceHandle(service);
        CloseServiceHandle(manager);
        return started;
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern nint OpenSCManagerW(string? machine, string? database, int access);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern nint OpenServiceW(nint manager, string name, int access);
    [DllImport("advapi32", SetLastError = true)] static extern bool StartServiceW(nint service, int count, nint arguments);
    [DllImport("advapi32")] static extern bool CloseServiceHandle(nint handle);
}
