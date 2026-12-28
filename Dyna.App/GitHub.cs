using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Dyna.App;

/// <summary>Sha256 is what GitHub computed when the file was uploaded.</summary>
sealed record Release(Version Version, string Url, string Sha256, long Size);

/// <summary>Finds and downloads the programs released by Dyna's developer.</summary>
static class GitHub
{
    static readonly HttpClient http = NewClient();
    internal static TimeSpan Stalled { get; set; } = TimeSpan.FromSeconds(60);

    static HttpClient NewClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Dyna"); // GitHub refuses requests without one
        return client;
    }

    /// <summary>The newest release of "Dyna" or "Snipper", or null when there is none with a file that can be checked.</summary>
    /// <param name="rather">A file to take instead of the program itself, where the release has it.</param>
    public static async Task<Release?> Latest(string program, CancellationToken stop, string? rather = null)
    {
        using var response = await http.GetAsync($"https://api.github.com/repos/Shashwat-Gupta57/{program}/releases/latest", stop);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // nothing released yet
        response.EnsureSuccessStatusCode();
        return Read(await response.Content.ReadAsStringAsync(stop), program, rather);
    }

    /// <summary>GitHub didn't answer, or not with a release.</summary>
    public static bool IsUnreachable(Exception e) => e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException;

    internal static Release? Read(string json, string program, string? rather = null)
    {
        using var release = JsonDocument.Parse(json);
        if (!Version.TryParse(release.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)) return null;
        foreach (var name in new[] { rather, program + ".exe" })
        foreach (var asset in release.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            // Never run a file that can't be checked, or that comes from anywhere else.
            if (url.StartsWith($"https://github.com/Shashwat-Gupta57/{program}/releases/download/", StringComparison.Ordinal) && digest.StartsWith("sha256:", StringComparison.Ordinal))
                return new(Installer.Three(version), url, digest["sha256:".Length..], asset.GetProperty("size").GetInt64());
        }
        return null;
    }

    public static async Task<string> Download(Release release, string path, IProgress<int> percent, CancellationToken stop)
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
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
            for (int n; (n = await Next()) > 0;)
            {
                await to.WriteAsync(buffer.AsMemory(0, n), stop);
                int now = (int)Math.Min(100, (done += n) * 100 / Math.Max(1, release.Size));
                if (now != told) percent.Report(told = now);
            }

            // The time limit of the client ends with the first answer; a connection that has died would be waited for forever.
            async Task<int> Next()
            {
                patience.CancelAfter(Stalled);
                try { return await from.ReadAsync(buffer, patience.Token); }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new HttpRequestException("Nothing came any more."); }
            }
        }
        await using (var file = File.OpenRead(path))
            if (Convert.ToHexString(await SHA256.HashDataAsync(file, stop)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return path;
        File.Delete(path);
        throw new InvalidDataException("The download was damaged, so it was not installed.");
    }
}
