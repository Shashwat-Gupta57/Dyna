using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>
/// What the tabs of browsers play, told by the Dyna extension (Dyna.Browser). Windows itself only hears of one tab per browser.
/// Each browser has a DynaLink.exe, which connects to a pipe here. A message is its length in four bytes, then JSON.
/// </summary>
sealed class BrowserTabs(Action changed)
{
    const int Longest = 1 << 20;

    /// <summary>One browser that is connected.</summary>
    sealed class Link(Stream pipe)
    {
        readonly SemaphoreSlim writing = new(1);
        /// <summary>The program of the browser.</summary>
        public string? Program;
        public bool Told, IsOld;
        public readonly ConcurrentDictionary<string, Media> Tabs = new();

        public async void Send(object message)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(message);
            await writing.WaitAsync();
            try { await pipe.WriteAsync((byte[])[.. BitConverter.GetBytes(json.Length), .. json]); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { } // the browser was closed
            finally { writing.Release(); }
        }
    }

    static int links; // a number for each, so that tabs of two browsers are never mixed up
    readonly ConcurrentDictionary<int, Link> connected = new();

    /// <summary>The extension is in this browser, given by its program. Raised on any thread.</summary>
    public static event Action<string>? Found;

    /// <summary>Whether the extension in this browser is older than the one Dyna has put in place. Raised on any thread, each time it connects.</summary>
    public static event Action<string, bool>? Checked;

    public static string PipeName { get; } = $"Dyna.Media.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    public async void Start()
    {
        for (; ; )
        {
            try
            {
                // Only for programs of the same user.
                var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 16, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                _ = Serve(pipe);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(5000).ConfigureAwait(false); } // too many, or the name is taken
        }
    }

    /// <summary>The names of the browsers whose tabs are known, and everything they play.</summary>
    public (HashSet<string> Browsers, List<Media> Playing) Read()
    {
        var links = connected.OrderBy(l => l.Key).Select(l => l.Value).Where(l => !l.Tabs.IsEmpty).ToList();
        return ([.. links.Select(l => InstalledBrowser.WindowsName(l.Program)).OfType<string>()], [.. links.SelectMany(l => l.Tabs.OrderBy(t => t.Key).Select(t => t.Value))]);
    }

    /// <summary>Whether what Windows tells of is among the tabs: it is of such a browser, or, where its name isn't known, the same song.</summary>
    internal static bool Covers((HashSet<string> Browsers, List<Media> Playing) told, Media fromWindows) =>
        told.Browsers.Any(b => fromWindows.Source.StartsWith(b)) || told.Playing.Any(t => t.Title == fromWindows.Title);

    /// <summary>Without the short videos, unless they are wanted. After <see cref="Covers"/>, or Windows' own word of them would bring them back.</summary>
    internal static IEnumerable<Media> Wanted(IEnumerable<Media> playing, bool shorts) => playing.Where(m => shorts || !m.Short);

    async Task Serve(NamedPipeServerStream pipe)
    {
        int number = Interlocked.Increment(ref links);
        // Found out here and not told by DynaLink: after an update, a browser keeps running the old one.
        var link = connected[number] = new(pipe) { Program = Desktop.StarterOf(pipe) };
        WebCalls.Instance.Browser($"{number}.", link.Send);
        if (link.Program is { } browser)
        {
            Found?.Invoke(browser);
            // It says its version at once, but the first ones say nothing.
            _ = Task.Delay(3000).ContinueWith(_ => { if (!link.Told && connected.ContainsKey(number)) Check(link, number, null); });
        }
        try
        {
            await using (pipe)
                while (await ReadMessage(pipe) is { } message)
                {
                    if (!Take(link, number, message)) continue;
                    changed();
                }
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { } // closed, or not what the extension sends
        connected.TryRemove(number, out _);
        WebCalls.Instance.Gone($"{number}.");
        changed();
    }

    static void Check(Link link, int number, string? version)
    {
        WebCalls.Instance.Program($"{number}.", link.Program, Version.TryParse(version, out var its) && its >= new Version(1, 11));
        (link.Told, link.IsOld) = (true, BrowserSetup.IsOld(version));
        if (link.Program is { } browser) Checked?.Invoke(browser, link.IsOld);
    }

    static async Task<byte[]?> ReadMessage(Stream pipe)
    {
        var length = new byte[4];
        if (await pipe.ReadAtLeastAsync(length, 4, throwOnEndOfStream: false) < 4) return null;
        int size = BitConverter.ToInt32(length);
        if (size is < 0 or > Longest) return null;
        var message = new byte[size];
        await pipe.ReadExactlyAsync(message);
        return message;
    }

    /// <summary>Returns whether what plays has changed.</summary>
    static bool Take(Link link, int number, byte[] message)
    {
        using var json = JsonDocument.Parse(message);
        var m = json.RootElement;
        var type = m.GetProperty("type").GetString();
        // Extensions before 1.10 only say when it is closed, and don't know whether its messages come.
        if (type is "callnotes" or "webcall" && link.IsOld) WebCalls.Instance.HasWhatsApp($"{number}.", notices: false);
        if (type == "webwhatsapp") WebCalls.Instance.HasWhatsApp($"{number}.", m.GetProperty("open").ValueKind == JsonValueKind.True, m.TryGetProperty("notices", out var tells) && tells.ValueKind == JsonValueKind.True);
        if (type == "callnotes" && m.GetProperty("text").GetString() is { Length: < 20_001 } notes) CallWindows.NoteWeb(notes);
        if (type == "browser") Check(link, number, m.TryGetProperty("version", out var version) ? version.GetString() : null);
        if (!m.TryGetProperty("id", out var tab)) return false; // only says that it is there
        var id = tab.GetString()!;
        link.Tabs.TryGetValue(id, out var before);
        switch (type)
        {
            case "gone": return link.Tabs.TryRemove(id, out _);
            case "webcall":
                WebCalls.Instance.Update($"{number}.{id}", m.GetProperty("call"), what => link.Send(new { type = "calldo", id, what }));
                return false;
            case "webcallframe":
                WebCalls.Instance.Frame($"{number}.{id}", Convert.FromBase64String(m.GetProperty("data").GetString()!));
                return false;
            case "webcallphoto":
                WebCalls.Instance.Photo($"{number}.{id}", m.GetProperty("data").GetString() is { } photo ? Player.Decode(Convert.FromBase64String(photo)) : null);
                return false;
            case "cover" when before is not null:
                var cover = m.GetProperty("data").GetString() is { } data ? Player.Decode(Convert.FromBase64String(data)) : null;
                link.Tabs[id] = before with { Cover = cover, Tint = cover is null ? Brushes.White : Player.TintOf(cover) };
                return true;
            case "tab":
                var now = Describe(m, what => link.Send(new { type = "do", id, what }), to => link.Send(new { type = "do", id, what = "seek", to = to.TotalSeconds }), on => link.Send(new { type = "do", id, what = "loop", to = on }));
                link.Tabs[id] = now with { Source = $"tab {number} {id}", App = link.Program ?? "", Cover = before?.Cover, Tint = before?.Tint ?? Brushes.White };
                return true;
            default: return false;
        }
    }

    /// <summary>What comes from a page may be anything.</summary>
    internal static Media Describe(JsonElement m, Action<string> send, Action<TimeSpan> seek, Action<bool> loop)
    {
        string Text(string name) => m.GetProperty(name).GetString() is { } text ? (text.Length > 300 ? text[..300] : text).ReplaceLineEndings(" ").Trim() : "";
        TimeSpan Seconds(string name) => TimeSpan.FromSeconds(Math.Clamp(m.GetProperty(name).GetDouble(), 0, 1_000_000));
        var length = Seconds("length");
        var title = Text("title");
        return new(title.Length > 0 ? title : Text("artist"), Text("artist"), m.GetProperty("playing").GetBoolean())
        {
            Position = Seconds("position"),
            PositionAt = DateTimeOffset.Now,
            Length = length,
            Rate = Math.Clamp(m.GetProperty("rate").GetDouble(), 0, 16),
            Previous = m.GetProperty("previous").GetBoolean() ? () => send("previous") : null,
            Toggle = () => send("toggle"),
            Next = m.GetProperty("next").GetBoolean() ? () => send("next") : null,
            Seek = length > TimeSpan.Zero ? seek : null,
            // A browser keeps the extension of an older Dyna until its next start, and that can't loop.
            Loop = m.TryGetProperty("loop", out var looping) ? loop : null,
            Looping = looping.ValueKind == JsonValueKind.True,
            Site = m.TryGetProperty("site", out var site) && site.GetString() is { Length: > 0 and < 254 } host ? host : "",
            Page = m.TryGetProperty("page", out var page) && page.GetString() is { Length: > 0 } tab ? tab[..Math.Min(tab.Length, 200)] : null,
            Floats = m.TryGetProperty("floats", out var floats) && floats.ValueKind == JsonValueKind.True,
            Short = m.TryGetProperty("short", out var isShort) && isShort.ValueKind == JsonValueKind.True, // older extensions don't tell
        };
    }
}
