using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;

namespace Dyna.App;

/// <summary>Downloads Snipper from its GitHub releases and has it install itself without windows.</summary>
static class SnipperSetup
{
    /// <summary>Older ones ignore the argument and open their windows.</summary>
    static readonly Version FirstQuiet = new(2, 5, 0);

    public static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Snipper", "Snipper.exe");
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "setup");

    public static bool IsInstalled => File.Exists(Exe);

    /// <summary>The release to install, or why there is none.</summary>
    public static async Task<(Release? Release, string? Problem)> Find(CancellationToken stop)
    {
        try
        {
            return Choose(await GitHub.Latest("Snipper", stop)) is { } release ? (release, null) : (null, "Its current release can't be installed from here yet.");
        }
        catch (Exception e) when (GitHub.IsUnreachable(e) && !stop.IsCancellationRequested)
        {
            return (null, "GitHub can't be reached. Are you online?");
        }
    }

    internal static Release? Choose(Release? newest) => newest?.Version >= FirstQuiet ? newest : null;

    /// <summary>Returns what went wrong, or null. Stopping is only possible until the download is complete.</summary>
    public static async Task<string?> Install(IProgress<string> progress, bool desktop, bool autostart, CancellationToken stop)
    {
        progress.Report("Connecting…"); // the download can take seconds to begin
        try
        {
            var (release, problem) = await Find(stop);
            if (release is null) return problem;
            var exe = await GitHub.Download(release, Path.Combine(Folder, "Snipper.exe"), new Progress<int>(p => progress.Report($"Downloading {p}%")), stop);
            progress.Report("Installing…");
            List<string> arguments = ["--quiet-install"];
            if (desktop) arguments.Add("--desktop");
            if (autostart) arguments.Add("--autostart");
            problem = Explain(await Run(exe, arguments));
            if (problem is null) Process.Start(Exe)?.Dispose(); // it asks for its shortcut now
            return problem;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return "Skipped."; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return "The download was interrupted."; }
        catch (InvalidDataException e) { return e.Message; }
        // Not signed yet, so Windows or an antivirus may not let it run.
        catch (Win32Exception e) { return $"Windows didn't start it: {e.Message}"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        finally
        {
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the uninstaller removes it
        }
    }

    /// <summary>It is never stopped halfway: that could leave a half-replaced program.</summary>
    internal static async Task<(int? Code, string Reason)> Run(string exe, IEnumerable<string> arguments)
    {
        using var setup = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8 })!;
        var reason = setup.StandardError.ReadToEndAsync();
        using var patience = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await setup.WaitForExitAsync(patience.Token); }
        catch (OperationCanceledException) { return (null, ""); }
        return (setup.ExitCode, (await reason).Trim());
    }

    internal static string? Explain((int? Code, string Reason) result) => result switch
    {
        (0, _) => null,
        (2, _) => "The running Snipper didn't close in time. Open it again if it is gone.",
        (null, _) => "It is taking very long, and may still finish.",
        (_, "") => "It failed without giving a reason.",
        (_, var reason) => reason,
    };
}
