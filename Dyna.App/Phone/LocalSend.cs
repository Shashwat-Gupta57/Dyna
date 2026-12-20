using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace Dyna.App.Phone;

/// <param name="Fingerprint">Of its certificate. It tells the device again when its address has changed, and that nobody else answers for it.</param>
public sealed record LocalSendDevice(string Name, string Address, string Fingerprint, bool Secure);

/// <summary>
/// Sends files to the LocalSend app, whose way of talking is public (github.com/localsend/protocol, version 2). The app has to be open,
/// and asks its user. Dyna only calls and never listens, so Windows' firewall has nothing to ask.
/// </summary>
static class LocalSend
{
    public const int Port = 53317;

    /// <summary>Asks every address of the local network. Only when the user looks for a device: a network may not like it.</summary>
    public static async Task<List<LocalSendDevice>> Search(CancellationToken stop)
    {
        var own = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();
        // shortcut: the 254 neighbours of each address, as LocalSend does it; larger networks need its multicast.
        var all = own.SelectMany(a => Enumerable.Range(1, 254).Select(i => { var b = a.GetAddressBytes(); b[3] = (byte)i; return new IPAddress(b); })).Distinct().Where(a => !own.Contains(a));
        var found = new ConcurrentBag<LocalSendDevice>();
        await Parallel.ForEachAsync(all, new ParallelOptions { MaxDegreeOfParallelism = 128, CancellationToken = stop }, async (address, s) =>
        {
            if (await Ask($"{address}", s) is { } device) found.Add(device);
        });
        return [.. found.DistinctBy(d => d.Fingerprint).OrderBy(d => d.Name)];
    }

    /// <summary>Who answers at this address, or null.</summary>
    public static async Task<LocalSendDevice?> Ask(string address, CancellationToken stop)
    {
        foreach (bool secure in new[] { true, false })
        {
            string? certificate = null;
            try
            {
                using var http = Client(secure ? c => { certificate = c; return true; } : null, TimeSpan.FromSeconds(3));
                var info = await http.GetFromJsonAsync<JsonElement>($"{Root(address, secure)}/info", stop);
                var name = info.GetProperty("alias").GetString() ?? "";
                return new(name.Length is > 0 and <= 100 ? name : "Phone", address, certificate ?? info.GetProperty("fingerprint").GetString() ?? "", secure);
            }
            catch (HttpRequestException e) when (secure && e.HttpRequestError == HttpRequestError.SecureConnectionError) { } // encryption is switched off there
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                stop.ThrowIfCancellationRequested();
                return null;
            }
        }
        return null;
    }

    const int LongestMessage = 16 * 1024; // longer ones the app takes as a file

    /// <param name="message">What is in the only file, when it is a text: the phone shows it, with a button to copy it.</param>
    public static async Task Send(LocalSendDevice to, IReadOnlyList<string> files, Action<long> sent, CancellationToken stop, string? message = null)
    {
        // The same device as when it was chosen, not just somebody at the same address.
        using var http = Client(to.Secure ? c => c == to.Fingerprint : null, Timeout.InfiniteTimeSpan);
        var root = Root(to.Address, to.Secure);
        var described = files.Select((path, i) => (Id: $"f{i}", Path: path, Info: new FileInfo(path))).ToList();
        using var answer = await http.PostAsJsonAsync($"{root}/prepare-upload", new
        {
            info = new { alias = Environment.MachineName, version = "2.1", deviceModel = "Windows", deviceType = "desktop", fingerprint = Me, port = Port, protocol = "https", download = false },
            files = described.ToDictionary(f => f.Id, f => new { id = f.Id, fileName = f.Info.Name, size = f.Info.Length, fileType = message is null ? "application/octet-stream" : "text/plain", preview = message is not null && f.Info.Length <= LongestMessage ? message : null }),
        }, stop);
        switch (answer.StatusCode)
        {
            case HttpStatusCode.NoContent: return;
            case HttpStatusCode.Unauthorized: throw new IOException("LocalSend on the phone asks for a PIN. Switch that off there.");
            case HttpStatusCode.Forbidden: throw new IOException("It was declined on the phone.");
            case HttpStatusCode.Conflict: throw new IOException("LocalSend on the phone is busy.");
        }
        answer.EnsureSuccessStatusCode();
        var session = await answer.Content.ReadFromJsonAsync<JsonElement>(stop);
        var id = Uri.EscapeDataString(session.GetProperty("sessionId").GetString()!);
        long before = 0;
        try
        {
            foreach (var f in described)
            {
                if (!session.GetProperty("files").TryGetProperty(f.Id, out var token)) continue; // not wanted there
                await using var file = File.OpenRead(f.Path);
                using var body = new Counted(file, done => sent(before + done));
                using var done = await http.PostAsync($"{root}/upload?sessionId={id}&fileId={f.Id}&token={Uri.EscapeDataString(token.GetString()!)}", body, stop);
                done.EnsureSuccessStatusCode();
                before += f.Info.Length;
            }
        }
        catch (OperationCanceledException)
        {
            try { await http.PostAsync($"{root}/cancel?sessionId={id}", null, CancellationToken.None); }
            catch (HttpRequestException) { } // it has gone as well
            throw;
        }
    }

    static readonly string Me = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    static string Root(string address, bool secure) => $"{(secure ? "https" : "http")}://{(address.Contains(':') ? address : $"{address}:{Port}")}/api/localsend/v2";

    /// <param name="accept">Given the fingerprint of the certificate, which every device makes itself.</param>
    static HttpClient Client(Func<string, bool>? accept, TimeSpan patience)
    {
        var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromMilliseconds(900), UseProxy = false };
        if (accept is not null) handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate is not null && accept(Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData())));
        return new HttpClient(handler) { Timeout = patience };
    }

    /// <summary>Tells how far it is.</summary>
    sealed class Counted(Stream file, Action<long> sent) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream to, TransportContext? context) => SerializeToStreamAsync(to, context, default);

        protected override async Task SerializeToStreamAsync(Stream to, TransportContext? context, CancellationToken stop)
        {
            var buffer = new byte[1 << 16];
            long done = 0;
            for (int n; (n = await file.ReadAsync(buffer, stop)) > 0;)
            {
                await to.WriteAsync(buffer.AsMemory(0, n), stop);
                sent(done += n);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = file.Length;
            return true;
        }
    }
}
