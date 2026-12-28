using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>
/// Closing the lid does nothing while the PC is about to shut down or hibernate. Otherwise Windows begins to sleep at the same moment, and what was asked
/// for is lost (seen on 2026-12-28, although it was asked for the moment the lid closed). What the lid did before is written down first, and given
/// back in any case: when it is over, or at the next start.
/// </summary>
static class Lid
{
    /// <summary>What closing it does in a power plan, plugged in and on battery. Others in tests.</summary>
    internal interface IPlan
    {
        Guid Active { get; }
        (uint PluggedIn, uint Battery)? Read(Guid plan);
        uint Write(Guid plan, (uint PluggedIn, uint Battery) action);
    }

    const uint Nothing = 0;
    const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", Name = "Dyna lid";
    /// <summary>Starts Dyna only to give the lid back.</summary>
    public const string Argument = "--lid";
    static readonly object gate = new();
    static readonly TimeSpan Most = TimeSpan.FromSeconds(30);
    static readonly System.Threading.Timer net = new(_ => Late());
    static DateTime due = DateTime.MaxValue;
    static bool isClosed;

    internal static IPlan Plan { get; set; } = new Windows();
    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna");
    /// <summary>What a PC does that is still on in a closed bag.</summary>
    internal static Action Sleep { get; set; } = Controls.Sleep;
    static string Kept => Path.Combine(Folder, "lid.txt");
    static string Notes => Path.Combine(Folder, "power.txt");

    /// <summary>Before the animation, so that it holds by the time the lid can be closed.</summary>
    public static void Hold()
    {
        lock (gate)
        {
            GiveBack();
            var plan = Plan.Active;
            if (Plan.Read(plan) is not { } was || was == (Nothing, Nothing)) return;
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Kept, $"{plan} {was.PluggedIn} {was.Battery}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // never without having it written down
            Note($"lid does nothing for now, Windows says {Plan.Write(plan, (Nothing, Nothing))}");
            // Without starting by itself, Dyna wouldn't be there to give it back after the PC was off.
            if (!Autostart.Enabled && Installer.IsInstalledCopy)
                using (var key = Registry.CurrentUser.CreateSubKey(RunOnce)) key.SetValue(Name, $"\"{Installer.Exe}\" {Argument}");
        }
    }

    public static void GiveBack()
    {
        lock (gate)
        {
            try
            {
                if (!File.Exists(Kept)) return;
                if (File.ReadAllText(Kept).Split(' ') is [var id, var pluggedIn, var battery] && Guid.TryParse(id, out var plan) && uint.TryParse(pluggedIn, out uint a) && uint.TryParse(battery, out uint b) && Plan.Read(plan) is { } now)
                    // Unless somebody has chosen something else since.
                    Note($"lid as before, Windows says {Plan.Write(plan, (now.PluggedIn == Nothing ? a : now.PluggedIn, now.Battery == Nothing ? b : now.Battery))}");
                File.Delete(Kept);
                using var key = Registry.CurrentUser.OpenSubKey(RunOnce, writable: true);
                key?.DeleteValue(Name, throwOnMissingValue: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next time
        }
    }

    /// <summary>Told by Windows, on any thread.</summary>
    public static void Moved(bool closed)
    {
        lock (gate)
        {
            isClosed = closed;
            bool held = File.Exists(Kept);
            if (held) Note(closed ? "lid closed" : "lid opened");
            // Something may keep the PC on, such as a question about unsaved work. It must not stay on in a bag.
            (due, _) = closed && held ? (DateTime.UtcNow + Most, net.Change(Most, Timeout.InfiniteTimeSpan)) : (DateTime.MaxValue, net.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
        }
    }

    internal static void Late()
    {
        lock (gate)
        {
            // Much later: the PC was off in between, and has just been opened.
            if (!isClosed || due == DateTime.MaxValue || DateTime.UtcNow - due > TimeSpan.FromSeconds(10)) return;
            GiveBack();
            Note("still on with the lid closed, so it sleeps");
        }
        Sleep();
    }

    /// <summary>Times and Windows' answers only, to see what happened with the lid closed.</summary>
    public static void Note(string what)
    {
        try
        {
            if (new FileInfo(Notes) is { Exists: true, Length: > 20_000 }) File.Delete(Notes);
            File.AppendAllText(Notes, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {what}\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    sealed class Windows : IPlan
    {
        static Guid buttons = new("4f971e89-eebd-4455-a8de-9e59040e7347"), lid = new("5ca83367-6e45-459f-a27b-476b1d01c936");

        public Guid Active
        {
            get
            {
                if (PowerGetActiveScheme(0, out nint at) != 0) return default;
                var plan = Marshal.PtrToStructure<Guid>(at);
                LocalFree(at);
                return plan;
            }
        }

        public (uint, uint)? Read(Guid plan) => PowerReadACValueIndex(0, ref plan, ref buttons, ref lid, out uint a) == 0 && PowerReadDCValueIndex(0, ref plan, ref buttons, ref lid, out uint b) == 0 ? (a, b) : null;

        public uint Write(Guid plan, (uint PluggedIn, uint Battery) action)
        {
            uint told = PowerWriteACValueIndex(0, ref plan, ref buttons, ref lid, action.PluggedIn) | PowerWriteDCValueIndex(0, ref plan, ref buttons, ref lid, action.Battery);
            var active = Active; // may be another one by now, and isn't changed
            return told | PowerSetActiveScheme(0, ref active);
        }

        [DllImport("kernel32")] static extern nint LocalFree(nint memory);
        [DllImport("powrprof")] static extern uint PowerGetActiveScheme(nint root, out nint plan);
        [DllImport("powrprof")] static extern uint PowerSetActiveScheme(nint root, ref Guid plan);
        [DllImport("powrprof")] static extern uint PowerReadACValueIndex(nint root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof")] static extern uint PowerReadDCValueIndex(nint root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof")] static extern uint PowerWriteACValueIndex(nint root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
        [DllImport("powrprof")] static extern uint PowerWriteDCValueIndex(nint root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
    }
}
