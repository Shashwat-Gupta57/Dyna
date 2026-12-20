using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Dyna.App;

/// <summary>Downloads Snipper from its GitHub releases and has it install itself without windows.</summary>
static class SnipperSetup
{
    internal sealed record Release(string Url, string Sha256, long Size);

    const string Latest = "https://api.github.com/repos/Shashwat-Gupta57/Snipper/releases/latest";
    const string Downloads = "https://github.com/Shashwat-Gupta57/Snipper/releases/download/";
    /// <summary>Older ones ignore the argument and open their windows.</summary>
    static readonly Version FirstQuiet = new(2, 5, 0);

    public static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Snipper", "Snipper.exe");
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "setup");
    static readonly HttpClient http = NewClient();

    public static bool IsInstalled => File.Exists(Exe);

    static HttpClient NewClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Dyna"); // GitHub refuses requests without one
        return client;
    }

    /// <summary>The release to install, or why there is none.</summary>
    public static async Task<(Release? Release, string? Problem)> Find(CancellationToken stop)
    {
        try
        {
            using var response = await http.GetAsync(Latest, stop);
            response.EnsureSuccessStatusCode();
            return Read(await response.Content.ReadAsStringAsync(stop)) is { } release ? (release, null) : (null, "Its current release can't be installed from here yet.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException || e is TaskCanceledException && !stop.IsCancellationRequested)
        {
            return (null, "GitHub can't be reached. Are you online?");
        }
    }

    internal static Release? Read(string json)
    {
        using var release = JsonDocument.Parse(json);
        if (!Version.TryParse(release.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version) || version < FirstQuiet) return null;
        foreach (var asset in release.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != "Snipper.exe") continue;
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            // Never run a file that can't be checked, or that comes from anywhere else.
            if (url.StartsWith(Downloads, StringComparison.Ordinal) && digest.StartsWith("sha256:", StringComparison.Ordinal))
                return new(url, digest["sha256:".Length..], asset.GetProperty("size").GetInt64());
        }
        return null;
    }

    /// <summary>Returns what went wrong, or null. Stopping is only possible until the download is complete.</summary>
    public static async Task<string?> Install(IProgress<string> progress, bool desktop, bool autostart, CancellationToken stop)
    {
        progress.Report("Connecting…"); // the download can take seconds to begin
        try
        {
            var (release, problem) = await Find(stop);
            if (release is null) return problem;
            var exe = await Download(release, Path.Combine(Folder, "Snipper.exe"), new Progress<int>(p => progress.Report($"Downloading {p}%")), stop);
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

    internal static async Task<string> Download(Release release, string path, IProgress<int> percent, CancellationToken stop)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var response = await http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, stop))
        {
            response.EnsureSuccessStatusCode();
            await using var from = await response.Content.ReadAsStreamAsync(stop);
            await using var to = File.Create(path);
            var buffer = new byte[1 << 17];
            long done = 0;
            int told = -1;
            for (int n; (n = await from.ReadAsync(buffer, stop)) > 0;)
            {
                await to.WriteAsync(buffer.AsMemory(0, n), stop);
                int now = (int)Math.Min(100, (done += n) * 100 / Math.Max(1, release.Size));
                if (now != told) percent.Report(told = now);
            }
        }
        await using (var file = File.OpenRead(path))
            if (Convert.ToHexString(await SHA256.HashDataAsync(file, stop)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return path;
        File.Delete(path);
        throw new InvalidDataException("The download was damaged, so it was not installed.");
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
