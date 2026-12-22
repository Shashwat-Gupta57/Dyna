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

    /// <summary>With Dyna's own updates, once an hour: a newer Stanex replaces the installed one, quietly. Not where data costs money (it is large).</summary>
    public static async Task Update()
    {
        if (InstalledVersion is not { } have || Updater.IsMetered()) return;
        var (release, _) = await Find(CancellationToken.None);
        if (release?.Version > have) await Install(new Progress<string>(), CancellationToken.None); // a playing Stanex can't be replaced: next hour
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
