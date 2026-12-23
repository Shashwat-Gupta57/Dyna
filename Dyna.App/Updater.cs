using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Windows.Networking.Connectivity;

namespace Dyna.App;

/// <summary>
/// Updates the installed copy from GitHub. The downloaded exe does the rest when it is started, as if it had been opened by hand:
/// it asks this copy to quit, takes its place and starts it again. Everything here runs on the window thread.
/// </summary>
static class Updater
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "update");
    static string? downloaded;
    static Version? failed; // in a way that would repeat itself

    public static Release? Found { get; private set; }
    public static bool IsBusy { get; private set; }
    public static bool IsReady => downloaded is not null && !IsBusy;
    public static string Status { get; private set; } = "";
    public static event Action? Changed;

    internal static bool IsNewer(Release? release, Version current) => release?.Version > current;

    public static async void Start(bool automatic)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (!IsBusy && downloaded is null)
        {
            // Left by the last update.
            try
            {
                File.Delete(Installer.Exe + ".old");
                if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // next start
        }
        for (; automatic; await Task.Delay(TimeSpan.FromHours(1)))
        {
            if (Settings.Current.AutoUpdate) Look();
            if (Settings.Current.StanexAutoUpdate) await StanexSetup.Update();
        }
    }

    /// <summary>Asks GitHub for a newer version, and downloads it if that is wanted.</summary>
    public static async void Look()
    {
        if (IsBusy || downloaded is not null) return;
        Show("Checking…", busy: true);
        try
        {
            var newest = await GitHub.Latest("Dyna", CancellationToken.None);
            Found = IsNewer(newest, Installer.Current) ? newest : null;
        }
        catch (Exception e) when (GitHub.IsUnreachable(e))
        {
            Show("GitHub can't be reached.");
            return;
        }
        if (Found is null) Show("Up to date");
        else if (Settings.Current.AutoUpdate && Found.Version != failed && !IsMetered()) await Download(Found);
        else Show("");
    }

    /// <summary>The button in the settings.</summary>
    public static async void Next()
    {
        if (IsBusy) return;
        if (downloaded is null && Found is null) Look();
        else
        {
            if (downloaded is null) await Download(Found!);
            if (IsReady) Install();
        }
    }

    static async Task Download(Release release)
    {
        Show("Connecting…", busy: true);
        try
        {
            var percent = new Progress<int>(p => { if (IsBusy) Show($"Downloading {p}%", busy: true); });
            downloaded = await GitHub.Download(release, Path.Combine(Folder, "Dyna.exe"), percent, CancellationToken.None);
            Show($"{release.Version} is ready");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or HttpIOException) { Show("The download was interrupted."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            failed = release.Version;
            Show(e.Message);
        }
    }

    /// <summary>Starts the new version, which closes this one.</summary>
    public static void Install()
    {
        try
        {
            Process.Start(downloaded!)?.Dispose();
            Show("Installing…", busy: true);
        }
        // Not signed yet, so Windows or an antivirus may not let it run.
        catch (Win32Exception e)
        {
            (failed, downloaded) = (Found?.Version, null);
            Show($"Windows didn't start it: {e.Message}");
        }
    }

    /// <summary>The download is large, so it isn't made unasked where data costs money.</summary>
    internal static bool IsMetered()
    {
        try { return NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost().NetworkCostType is NetworkCostType.Fixed or NetworkCostType.Variable; }
        catch (Exception) { return false; } // Windows can't tell
    }

    static void Show(string status, bool busy = false)
    {
        (Status, IsBusy) = (status, busy);
        Changed?.Invoke();
    }
}
