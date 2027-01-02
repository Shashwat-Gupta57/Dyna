using System.IO;
using System.Net.Http;

namespace Dyna.App.Phone;

enum ShareStage { Offer, Sending, Sent, Failed }

/// <summary>One line of the share island.</summary>
/// <param name="Title">The phone, the file, or what went wrong.</param>
/// <param name="Progress">From 0 to 1, or null when it can't be told.</param>
/// <param name="Targets">To drop on while something is dragged, or to try instead after a failure.</param>
sealed record ShareState(ShareStage Stage, string Title, double? Progress, IReadOnlyList<PhoneTarget> Targets)
{
    /// <summary>Of what was dropped together. 0 for the places to drop on.</summary>
    public int Id { get; init; }
    /// <summary>The phone takes only one after the other this way, and another one is being sent.</summary>
    public bool IsWaiting { get; init; }
    /// <summary>Text is dragged, not files.</summary>
    public bool IsText { get; init; }
    /// <summary>What to say when it is done.</summary>
    public string Done { get; init; } = "Sent";
}

/// <summary>
/// The share island: it comes while files or text are dragged, sends what is dropped on it, and offers the other ways when one fails.
/// More can be dropped while something is being sent. Each drop has a line of its own, the newest above the others.
/// Everything here runs on the window thread. Times are in milliseconds.
/// </summary>
sealed class Sharing(Func<bool, IReadOnlyList<PhoneTarget>> known, Func<PhoneTarget, IReadOnlyList<string>, Action<double?>, CancellationToken, Task> send)
{
    const int BeforeOffer = 200, AfterDrag = 500 /* the drop is told a moment after the button is up */, Done = 4000, Problem = 20_000;

    /// <summary>What was dropped together.</summary>
    sealed class Drop
    {
        public IReadOnlyList<string> Files = [];
        public required ShareState State;
        public CancellationTokenSource? Sending;
        public Stay? Stay;
    }

    readonly List<Drop> drops = []; // the newest first
    readonly Dictionary<PhoneTarget, SemaphoreSlim> lines = [];
    ShareState? offer;
    long? dragged, over;
    int last;

    /// <summary>The places to drop on, if something is dragged, and then every drop.</summary>
    public IReadOnlyList<ShareState> Rows => offer is null && drops.Count == 0 ? [] : [.. offer is null ? [] : new[] { offer }, .. drops.Select(d => d.State)];

    /// <param name="dragging">Files or text are being dragged.</param>
    public void Tick(bool dragging, bool mouseOn, long now, bool isText = false)
    {
        drops.RemoveAll(d => d.Stay?.ShouldLeave(mouseOn, now) == true);
        dragged = dragging ? dragged ?? now : null;
        if (dragging) over = null;
        if (offer is not null)
        {
            if (!dragging && now - (over ??= now) >= AfterDrag) offer = null;
        }
        else if (now - dragged >= BeforeOffer && known(isText) is { Count: > 0 } targets) offer = new(ShareStage.Offer, targets[0].Name, null, targets) { IsText = isText };
    }

    public void Send(IReadOnlyList<string> dropped, PhoneTarget to)
    {
        (offer, dragged) = (null, null);
        var drop = new Drop { State = new(ShareStage.Sending, "", null, []) { Id = ++last } };
        drops.Insert(0, drop);
        if (dropped.Count == 0)
        {
            End(drop, ShareStage.Failed, "The other program didn't hand it over. Save it first, then drag the file.", []);
            return;
        }
        drop.Files = [.. dropped.Where(File.Exists)];
        if (drop.Files.Count < dropped.Count) End(drop, ShareStage.Failed, "Only files can be sent, not folders.", []);
        else Send(drop, to);
    }

    async void Send(Drop drop, PhoneTarget to)
    {
        var files = drop.Files;
        var text = Dragged.TextIn(files);
        var what = text is not null ? Start(text) : files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} files";
        using var stop = drop.Sending = new();
        drop.Stay = null;
        // Phone Link and the clipboard take everything at once. LocalSend answers that it is busy, and Bluetooth has one connection.
        SemaphoreSlim? line = null;
        if (to.Way is PhoneWay.LocalSend or PhoneWay.Bluetooth && !lines.TryGetValue(to, out line)) lines[to] = line = new(1);
        drop.State = new(ShareStage.Sending, what, null, []) { Id = drop.State.Id, IsWaiting = line?.CurrentCount == 0 };
        var window = SynchronizationContext.Current ?? new();
        bool isOn = false;
        try
        {
            if (line is not null)
            {
                await line.WaitAsync(stop.Token);
                isOn = true;
                drop.State = drop.State with { IsWaiting = false };
            }
            await send(to, files, p => window.Post(_ => { if (drop.Sending == stop) drop.State = drop.State with { Progress = p }; }, null), stop.Token);
            End(drop, ShareStage.Sent, what, [], to.Way == PhoneWay.Clipboard ? "Copied" : "Sent");
            Dragged.Forget(files);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { drops.Remove(drop); }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            End(drop, ShareStage.Failed, e is IOException ? e.Message : $"{to.WayName} didn't work.", [.. known(text is not null).Where(t => t != to)]);
        }
        finally
        {
            drop.Sending = null;
            if (isOn) line!.Release();
        }
    }

    /// <summary>Another way, for the same files.</summary>
    public void Retry(int id, PhoneTarget to)
    {
        if (drops.Find(d => d.State.Id == id) is { Sending: null } drop) Send(drop, to);
    }

    /// <summary>Stops sending, or puts the line away.</summary>
    public void Cancel(int id)
    {
        if (drops.Find(d => d.State.Id == id) is not { } drop) return;
        if (drop.Sending is { } sending) sending.Cancel();
        else drops.Remove(drop);
    }

    /// <summary>The first words.</summary>
    internal static string Start(string text)
    {
        var words = string.Join(' ', text[..Math.Min(text.Length, 200)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return words.Length > 60 ? words[..60] : words;
    }

    static void End(Drop drop, ShareStage stage, string title, IReadOnlyList<PhoneTarget> others, string done = "Sent")
    {
        drop.Sending = null;
        drop.State = new(stage, title, null, others) { Id = drop.State.Id, Done = done };
        drop.Stay = new(Environment.TickCount64, announced: false);
        drop.Stay.Announce(Environment.TickCount64, stage == ShareStage.Sent ? Done : Problem);
    }
}
