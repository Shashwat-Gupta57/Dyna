using System.Diagnostics;
using System.Runtime.InteropServices;
using Dyna.Extensions;
using Microsoft.Win32;

namespace Dyna.Lenovo;

/// <summary>
/// Lenovo's "Intelligent Cooling" on laptops that are not for gaming, such as IdeaPad, ThinkBook and Yoga: what Fn+Q switches there.
/// One of two services does it, depending on its age. It takes numbers as commands, which Windows lets every user send,
/// and writes the mode to the registry. The numbers are those of Legion Toolkit.
/// </summary>
sealed class PowerService : ISystemModes
{
    const string NewService = "LenovoProcessManagement", OldService = "LITSSVC";
    const string NewKey = @"SYSTEM\CurrentControlSet\Services\LenovoProcessManagement\Performance\PowerSlider", OldKey = @"SYSTEM\CurrentControlSet\Services\LITSSVC\LNBITS\IC\MMC";

    public IReadOnlyList<SystemMode> All { get; } = [new("saver", "Battery saver", ModeLook.Calm), new("auto", "Intelligent", ModeLook.Steady), new("extreme", "Extreme", ModeLook.Power)];

    public string? Current() => Current(Read);

    internal static string? Current(Func<string, string, int?> read)
    {
        if (IsNew(read))
        {
            bool versioned = (read(NewKey, "ITS_FN_Capability") & 0x10) is > 0;
            var (first, second) = versioned ? ("ITS_CurrentSettingV", "ITS_CurrentSetting") : ("ITS_CurrentSetting", "ITS_CurrentSettingV");
            return (read(NewKey, first) ?? read(NewKey, second)) switch { 0 => "auto", 1 => "saver", 3 or 4 => "extreme", _ => null };
        }
        return (read(OldKey, "AutomaticModeSetting"), read(OldKey, "CurrentSetting")) switch { (2, 0) => "auto", (1, 1) => "saver", (1, 3) => "extreme", _ => null };
    }

    static bool IsNew(Func<string, string, int?> read) => read(NewKey, "Version") >= 8192;

    /// <summary>The service, and what it has to be told.</summary>
    internal static (string Service, int[] Commands) CommandsFor(string id, Func<string, string, int?> read) => IsNew(read)
        ? (NewService, id switch { "auto" => [163], "saver" => [164], "extreme" => [165], _ => [] })
        : (OldService, id switch { "auto" => [135], "saver" => [134, 146], "extreme" => [134, 148], _ => [] });

    public void Set(string id)
    {
        var (name, commands) = CommandsFor(id, Read);
        nint manager = OpenSCManagerW(null, null, 1 /* connect */);
        nint service = OpenServiceW(manager, name, 0x100 /* commands of its own */);
        try
        {
            if (service == 0 || !commands.All(c => ControlService(service, c, out _))) return;
        }
        finally
        {
            CloseServiceHandle(service);
            CloseServiceHandle(manager);
        }
        var waiting = Stopwatch.StartNew();
        while (Current() != id && waiting.ElapsedMilliseconds < 3000) Thread.Sleep(50);
    }

    static int? Read(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceStatus { public int Type, State, Accepts, ExitCode, OwnCode, Step, Hint; }

    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern nint OpenSCManagerW(string? machine, string? database, int access);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern nint OpenServiceW(nint manager, string name, int access);
    [DllImport("advapi32")] static extern bool ControlService(nint service, int command, out ServiceStatus status);
    [DllImport("advapi32")] static extern bool CloseServiceHandle(nint handle);
}
