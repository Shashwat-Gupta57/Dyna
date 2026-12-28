using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Net.Http;

namespace Dyna.App;

/// <summary>
/// Stanex, the startup animations executor (github.com/Shashwat-Gupta57/Stanex): after a power-on, your desktop builds itself. Downloaded
/// from its GitHub releases; it installs itself quietly, for this user only.
/// </summary>
static class StanexSetup
{
    public static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Stanex", "Stanex.exe");
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "setup-stanex");

    public static bool IsInstalled => File.Exists(Exe);

    /// <summary>The version installed, or null.</summary>
    public static Version? InstalledVersion => IsInstalled && Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion, out var version) ? version : null;

    /// <summary>Whether Stanex starts before Explorer at sign-in (its --shell-on), so a start from shutdown is black before the desktop.</summary>
    public static bool IsShell => Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\Winlogon")?.GetValue("Shell") is string shell && shell.Contains("Stanex", StringComparison.OrdinalIgnoreCase);

    /// <summary>Stanex itself changes it, and remembers it across updates. Returns what went wrong, or null.</summary>
    public static async Task<string?> SetShell(bool on)
    {
        try { return SnipperSetup.Explain(await SnipperSetup.Run(Exe, [on ? "--shell-on" : "--shell-off"])); }
        catch (Win32Exception e) { return e.Message; }
    }

    /// <summary>How the update is going, or how the last one went. Everything on the window thread.</summary>
    public static string Status { get; private set; } = "";
    public static bool IsBusy { get; private set; }
    public static event Action? Changed;

    static void Show(string status, bool busy = false)
    {
        (Status, IsBusy) = (status, busy);
        Changed?.Invoke();
    }

    /// <summary>The button in the settings, and once an hour: looks on GitHub now, and installs a newer one.</summary>
    public static async Task CheckNow()
    {
        if (IsBusy || InstalledVersion is not { } have) return;
        Show("Checking…", busy: true);
        try
        {
            var (release, problem) = await Find(CancellationToken.None);
            if (release is null) Show(problem ?? "");
            else if (!(release.Version > have)) Show("Up to date");
            else
            {
                string? wrong = await Install(new Progress<string>(p => { if (IsBusy) Show(p, busy: true); }), CancellationToken.None);
                Show(wrong ?? $"Updated to {release.Version.ToString(3)}");
            }
        }
        finally { if (IsBusy) Show(""); }
    }

    /// <summary>Once an hour (<see cref="Settings.StanexAutoUpdate"/>): a newer Stanex replaces the installed one, quietly. Not where data costs money (it is large).</summary>
    public static async Task Update()
    {
        if (!Updater.IsMetered()) await CheckNow(); // a playing Stanex can't be replaced: next hour
    }

    /// <summary>The release to install, or why there is none.</summary>
    public static async Task<(Release? Release, string? Problem)> Find(CancellationToken stop)
    {
        try { return await GitHub.Latest("Stanex", stop) is { } release ? (release, null) : (null, "It has no release to install yet."); }
        catch (Exception e) when (GitHub.IsUnreachable(e) && !stop.IsCancellationRequested) { return (null, "GitHub can't be reached. Are you online?"); }
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public static async Task<string?> Install(IProgress<string> progress, CancellationToken stop)
    {
        progress.Report("Connecting…");
        try
        {
            var (release, problem) = await Find(stop);
            if (release is null) return problem;
            var exe = await GitHub.Download(release, Path.Combine(Folder, "Stanex.exe"), new Progress<int>(p => progress.Report($"Downloading {p}%")), stop);
            progress.Report("Installing…");
            return SnipperSetup.Explain(await SnipperSetup.Run(exe, ["--quiet-install"]));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return "Skipped."; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return "The download was interrupted."; }
        catch (InvalidDataException e) { return e.Message; }
        catch (Win32Exception e) { return $"Windows didn't start it: {e.Message}"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        finally
        {
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Stanex's black is over the screen (it sets this event once it is, and it goes when Stanex ends).</summary>
    public static bool IsCovering
    {
        get
        {
            if (!EventWaitHandle.TryOpenExisting(@"Local\Stanex.Covering", out var covering)) return false;
            using (covering) return covering.WaitOne(0);
        }
    }

    /// <summary>
    /// The PC is back from hibernation: Stanex looks whether there is something to play, and is black within a moment. Its own task does the same, but
    /// about three seconds later. Versions before 1.4 have only that.
    /// </summary>
    public static void Start()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(Exe)!, "StanexStart.exe"), "--start") { UseShellExecute = false })?.Dispose(); }
        catch (Win32Exception) { }
    }

    /// <summary>Plays it now.</summary>
    public static void Try()
    {
        try { Process.Start(new ProcessStartInfo(Exe, "--try") { UseShellExecute = false })?.Dispose(); }
        catch (Win32Exception) { } // removed meanwhile
    }

    /// <summary>
    /// Whether Windows started anew since then: from shutdown, or waking from hibernation (Kernel-Boot event 27, which waking from sleep doesn't
    /// write). Stanex plays then, so Dyna's own animation for waking steps aside.
    /// </summary>
    public static bool StartedSince(DateTime utc)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]") { ReverseDirection = true });
            using var newest = reader.ReadEvent();
            return newest?.TimeCreated?.ToUniversalTime() > utc;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { return false; }
    }
}
