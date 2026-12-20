using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Dyna.App;

public enum Sensor { Microphone, Camera, Location }

/// <summary>An app uses one of them.</summary>
/// <param name="App">Its program, or the family name of a package. Empty when Windows doesn't say which app it is.</param>
/// <param name="InUse">Now. A location is asked for and that's it.</param>
/// <param name="Stopped">It records, but only silence.</param>
sealed record SensorUse(string App, string Name, Sensor Sensor, bool InUse, bool Stopped = false)
{
    /// <summary>A program that can be closed, and not one of Windows itself.</summary>
    public bool CanClose => App.Contains('\\') && !App.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);

    /// <summary>All of it in one sentence: who, and what they do.</summary>
    public static (string Who, string What) Say(IReadOnlyList<SensorUse> uses)
    {
        var heard = uses.Where(u => !u.Stopped).ToList();
        if (heard.Count == 0) return (And(uses.Select(u => u.Name)), "Microphone stopped");
        bool now = heard.Any(u => u.InUse && u.Sensor != Sensor.Location), several = heard.Select(u => u.Name).Distinct().Count() > 1;
        return (And(heard.Select(u => u.Name)), $"{(!now ? "used" : several ? "are using" : "is using")} your {And(heard.Select(u => u.Sensor).Order().Select(s => s.ToString().ToLowerInvariant()))}");
    }

    static string And(IEnumerable<string> names)
    {
        var all = names.Distinct().ToList();
        return all.Count < 2 ? string.Concat(all) : $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}";
    }

    /// <summary>What was told before stays there, and what is new joins it.</summary>
    public static List<SensorUse> Join(IReadOnlyList<SensorUse> before, IReadOnlyList<SensorUse> now) =>
        [.. before.Select(b => now.FirstOrDefault(n => b.IsSameAs(n)) ?? b with { InUse = false }), .. now.Where(n => !before.Any(n.IsSameAs))];

    bool IsSameAs(SensorUse other) => (App, Sensor) == (other.App, other.Sensor);
}

/// <summary>What is worth telling: an app that starts to use something, but not each time it stops for a moment.</summary>
sealed class SensorLog
{
    const int Pause = 10_000, Places = 3_600_000 /* some apps ask for the location every few minutes */, Unnamed = 4 * Places; // mostly Windows itself
    readonly Dictionary<(string, Sensor), long> seen = [];

    public bool IsNews(IEnumerable<SensorUse> uses, long now)
    {
        bool news = false;
        foreach (var use in uses)
        {
            var key = (use.App, use.Sensor);
            bool again = seen.TryGetValue(key, out long last) && now - last < (use.Sensor != Sensor.Location ? Pause : use.App.Length > 0 ? Places : Unnamed);
            if (!again) news = true;
            if (!again || use.Sensor != Sensor.Location) seen[key] = now;
        }
        return news;
    }
}

/// <summary>
/// Which apps use the microphone, the camera or the location. Nothing is recorded or looked at, and no administrator rights are needed.
/// </summary>
sealed class SensorWatch
{
    const int PlaceShown = 6000;
    readonly CameraWatch camera = new();
    readonly LocationWatch location = new();
    readonly ConcurrentQueue<string> allowed = new();
    static readonly ConcurrentDictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
    long next;
    int looking;
    volatile IReadOnlyList<SensorUse> current = [];

    public IReadOnlyList<SensorUse> Current => current;

    public void Tick(long now)
    {
        while (allowed.TryDequeue(out var app))
            if (Settings.Current.Microphones.TryGetValue(app, out bool stopped) && !stopped)
            {
                Settings.Current.Microphones.Remove(app);
                Settings.Current.Save();
            }
        // shortcut: shorter uses of the microphone can be missed, listen to Core Audio's new sessions if that matters
        if (now < next || Interlocked.Exchange(ref looking, 1) == 1) return;
        next = now + 1000;
        var wanted = new Dictionary<string, bool>(Settings.Current.Microphones, StringComparer.OrdinalIgnoreCase);
        _ = Task.Run(() =>
        {
            try { current = [.. Microphones(wanted), .. Cameras(), .. Places(now)]; }
            catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { } // such as a microphone that was just unplugged
            finally { looking = 0; }
        });
    }

    /// <summary>The app gets silence from now on, also after it was started again: Windows remembers it.</summary>
    public void Stop(string app, bool stop)
    {
        Settings.Current.Microphones[app] = stop;
        Settings.Current.Save();
        next = 0;
    }

    /// <summary>All of its processes. What isn't saved there is lost, so this is asked twice.</summary>
    public static void Close(string app) => Task.Run(() =>
    {
        foreach (var process in Process.GetProcesses())
            using (process)
                try { if (string.Equals(Desktop.ProgramOf(process.Id), app, StringComparison.OrdinalIgnoreCase)) process.Kill(); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { } // has just ended, or runs as administrator
    });

    List<SensorUse> Microphones(Dictionary<string, bool> wanted)
    {
        var recording = new List<(string App, bool Muted)>();
        using var devices = new MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (device)
            {
                var sessions = device.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                    using (var session = sessions[i])
                    {
                        int id = (int)session.GetProcessID;
                        if (session.State != AudioSessionState.AudioSessionStateActive || id == 0 || id == Environment.ProcessId || AppOf(id) is not { } app) continue;
                        var volume = session.SimpleAudioVolume;
                        if (wanted.TryGetValue(app, out bool stop))
                        {
                            if (volume.Mute != stop) volume.Mute = stop;
                            if (!stop) allowed.Enqueue(app);
                        }
                        recording.Add((app, volume.Mute));
                    }
            }
        return [.. recording.GroupBy(r => r.App).Select(r => new SensorUse(r.Key, NameOf(r.Key), Sensor.Microphone, true, r.All(s => s.Muted)))];
    }

    IEnumerable<SensorUse> Cameras() => camera.Processes.Select(AppOf).OfType<string>().Distinct().Select(app => new SensorUse(app, NameOf(app), Sensor.Camera, true));

    readonly Dictionary<string, long> places = [];

    IEnumerable<SensorUse> Places(long now)
    {
        foreach (var app in location.News(now)) places[app] = now;
        return [.. places.Where(p => now - p.Value < PlaceShown).Select(p => new SensorUse(p.Key, NameOf(p.Key), Sensor.Location, true))];
    }

    /// <summary>The services of Windows itself are left out, such as the one that signs in by face.</summary>
    static string? AppOf(int process) => Desktop.OwnerOf(process) is { } program && !program.EndsWith(@"\svchost.exe", StringComparison.OrdinalIgnoreCase) ? program : null;

    internal static string NameOf(string app) => names.GetOrAdd(app, static app =>
    {
        if (app.Length == 0) return "An app";
        try
        {
            // Programs of packages often have names nobody knows. Their folder is called Name_Version_Processor_Resource_Publisher.
            var folder = app.Split('\\').SkipWhile(f => !f.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault()?.Split('_');
            var family = !app.Contains('\\') ? app : folder?.Length == 5 ? $"{folder[0]}_{folder[4]}" : null;
            if (family is not null && new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", family).FirstOrDefault()?.DisplayName is { Length: > 0 } name) return name;
            if (!app.Contains('\\')) return app.Split('_')[0];
            return FileVersionInfo.GetVersionInfo(app).FileDescription?.Trim() is { Length: > 0 and < 60 } description ? description : Path.GetFileNameWithoutExtension(app);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException) { return Path.GetFileNameWithoutExtension(app); }
    });
}

/// <summary>Who asks for the location. It is over in a moment, so only that it happened can be seen.</summary>
sealed class LocationWatch
{
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\";
    const int Settle = 3000;
    Dictionary<string, long>? before;
    readonly ulong signal = SignalName();
    uint? counted;
    long? unnamed; // since when a use is known that nobody has been named for
    long named = -Settle;

    /// <summary>The apps that have asked since the last time. Empty for one that Windows doesn't name.</summary>
    public List<string> News(long now) => News(now, Count(), Read());

    /// <summary>
    /// Windows 11 writes who it was into the registry. Its newer permissions (Insider versions of 2026) keep that in a file only administrators can read;
    /// then there is still a counter of Windows that goes up with every use.
    /// </summary>
    internal List<string> News(long now, uint? count, Dictionary<string, long> entries)
    {
        var news = before is null ? [] : entries.Where(e => !before.TryGetValue(e.Key, out long time) || time < e.Value).Select(e => e.Key).ToList();
        before = entries;
        if (news.Count > 0) (named, unnamed) = (now, null);
        else if (count != counted && counted is not null && now - named >= Settle) unnamed ??= now;
        counted = count;
        // Those of the PC itself are services, which nobody has started.
        var apps = news.Where(n => !n.StartsWith('*')).ToList();
        if (now - unnamed >= Settle)
        {
            unnamed = null;
            apps.Add("");
        }
        return apps;
    }

    static Dictionary<string, long> Read()
    {
        var entries = new Dictionary<string, long>();
        foreach (var (hive, mark) in new[] { (Registry.CurrentUser, ""), (Registry.LocalMachine, "*") })
        {
            using var packages = hive.OpenSubKey(Store + @"ConsentStore\location");
            using var programs = packages?.OpenSubKey("NonPackaged");
            foreach (var (key, isProgram) in new[] { (packages, false), (programs, true) })
                foreach (var name in key?.GetSubKeyNames() ?? [])
                {
                    using var app = key!.OpenSubKey(name);
                    if (app?.GetValue("LastUsedTimeStart") is long time) entries[mark + (isProgram ? name.Replace('#', '\\') : name)] = time;
                }
        }
        return entries;
    }

    static ulong SignalName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Store + @"Capabilities\location");
        return key?.GetValue("UsageChangeWnf") is long name ? (ulong)name : 0;
    }

    /// <remarks>Not documented by Microsoft. It is only read, and where it isn't there, only named apps are told.</remarks>
    uint? Count()
    {
        uint size = 0;
        ulong name = signal;
        return name != 0 && NtQueryWnfStateData(ref name, 0, 0, out uint count, 0, ref size) == 0 ? count : null;
    }

    [DllImport("ntdll")] static extern int NtQueryWnfStateData(ref ulong name, nint type, nint scope, out uint count, nint data, ref uint size);
}

/// <summary>Windows tells which processes have a camera open, whenever that changes.</summary>
sealed class CameraWatch : CameraWatch.ICallback
{
    volatile int[] processes = [];
    IMonitor? monitor; // ends when it is collected

    public IReadOnlyList<int> Processes => processes;

    public CameraWatch() => Task.Run(() =>
    {
        try
        {
            if (MFStartup(0x20070 /* version 2 */, 1 /* without sockets */) == 0 && MFCreateSensorActivityMonitor(this, out monitor) == 0) monitor.Start();
        }
        catch (DllNotFoundException) { } // Windows N without its media features
    });

    /// <summary>All cameras in use, each time.</summary>
    int ICallback.OnActivitiesReport(IReports reports)
    {
        var open = new List<int>();
        if (reports.GetCount(out uint cameras) == 0)
            for (uint c = 0; c < cameras; c++)
            {
                if (reports.GetActivityReport(c, out var camera) != 0 || camera.GetProcessCount(out uint count) != 0) continue;
                for (uint p = 0; p < count; p++)
                    if (camera.GetProcessActivity(p, out var process) == 0 && process.GetStreamingState(out int streaming) == 0 && streaming != 0 && process.GetProcessId(out uint id) == 0) open.Add((int)id);
            }
        processes = [.. open.Distinct()];
        return 0;
    }

    [DllImport("mfplat")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfsensorgroup")] static extern int MFCreateSensorActivityMonitor(ICallback callback, out IMonitor monitor);

    [ComImport, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICallback { [PreserveSig] int OnActivitiesReport(IReports reports); }

    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMonitor { [PreserveSig] int Start(); [PreserveSig] int Stop(); }

    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IReports { [PreserveSig] int GetCount(out uint count); [PreserveSig] int GetActivityReport(uint index, out ICamera camera); }

    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICamera
    {
        [PreserveSig] int GetFriendlyName(nint text, uint size, nint written);
        [PreserveSig] int GetSymbolicLink(nint text, uint size, nint written);
        [PreserveSig] int GetProcessCount(out uint count);
        [PreserveSig] int GetProcessActivity(uint index, out IProcess process);
    }

    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProcess { [PreserveSig] int GetProcessId(out uint id); [PreserveSig] int GetStreamingState(out int streaming); }
}
