using System.IO;
using System.Net.Http;

namespace Dyna.App.Phone;

enum ShareStage { Offer, Sending, Sent, Failed }

/// <param name="Title">The phone, the file, or what went wrong.</param>
/// <param name="Progress">From 0 to 1, or null when it can't be told.</param>
/// <param name="Targets">To drop on while something is dragged, or to try instead after a failure.</param>
sealed record ShareState(ShareStage Stage, string Title, double? Progress, IReadOnlyList<PhoneTarget> Targets)
{
    /// <summary>Text is dragged, not files.</summary>
    public bool IsText { get; init; }
    /// <summary>What to say when it is done.</summary>
    public string Done { get; init; } = "Sent";
}

/// <summary>
/// The share island: it comes while files or text are dragged, sends what is dropped on it, and offers the other ways when one fails.
/// Everything here runs on the window thread. Times are in milliseconds.
/// </summary>
sealed class Sharing(Func<bool, IReadOnlyList<PhoneTarget>> known, Func<PhoneTarget, IReadOnlyList<string>, Action<double?>, CancellationToken, Task> send)
{
    const int BeforeOffer = 200, AfterDrag = 500 /* the drop is told a moment after the button is up */, Done = 4000, Problem = 20_000;

    IReadOnlyList<string> files = [];
    CancellationTokenSource? sending;
    long? dragged, over;
    Stay? stay;

    public ShareState? State { get; private set; }

    /// <param name="dragging">Files or text are being dragged.</param>
    public void Tick(bool dragging, bool mouseOn, long now, bool isText = false)
    {
        dragged = dragging ? dragged ?? now : null;
        if (dragging) over = null;
        switch (State?.Stage)
        {
            case ShareStage.Sending: return;
            case ShareStage.Offer when !dragging:
                if (now - (over ??= now) >= AfterDrag) State = null;
                return;
            case ShareStage.Offer: return;
            case ShareStage.Sent or ShareStage.Failed when stay!.ShouldLeave(mouseOn, now):
                State = null;
                break;
        }
        // Something new comes before the end of the last one.
        if (now - dragged >= BeforeOffer && known(isText) is { Count: > 0 } targets) State = new(ShareStage.Offer, targets[0].Name, null, targets) { IsText = isText };
    }

    public async void Send(IReadOnlyList<string> dropped, PhoneTarget to)
    {
        if (State?.Stage == ShareStage.Sending) return;
        if (dropped.Count == 0)
        {
            End(ShareStage.Failed, "The other program didn't hand it over. Save it first, then drag the file.", []);
            return;
        }
        files = [.. dropped.Where(File.Exists)];
        if (files.Count < dropped.Count)
        {
            End(ShareStage.Failed, "Only files can be sent, not folders.", []);
            return;
        }
        var text = Dragged.TextIn(files);
        var what = text is not null ? Start(text) : files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} files";
        State = new(ShareStage.Sending, what, null, []);
        using var stop = sending = new();
        var window = SynchronizationContext.Current ?? new();
        try
        {
            await send(to, files, p => window.Post(_ => { if (sending == stop && State?.Stage == ShareStage.Sending) State = State with { Progress = p }; }, null), stop.Token);
            End(ShareStage.Sent, what, [], to.Way == PhoneWay.Clipboard ? "Copied" : "Sent");
            Dragged.Forget(files);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { State = null; }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            End(ShareStage.Failed, e is IOException ? e.Message : $"{to.WayName} didn't work.", [.. known(text is not null).Where(t => t != to)]);
        }
        finally { sending = null; }
    }

    /// <summary>Another way, for the same files.</summary>
    public void Retry(PhoneTarget to) => Send(files, to);

    /// <summary>Stops sending, or puts the island away.</summary>
    public void Cancel()
    {
        if (sending is null) State = null;
        else sending.Cancel();
    }

    /// <summary>The first words.</summary>
    internal static string Start(string text)
    {
        var words = string.Join(' ', text[..Math.Min(text.Length, 200)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return words.Length > 60 ? words[..60] : words;
    }

    void End(ShareStage stage, string title, IReadOnlyList<PhoneTarget> others, string done = "Sent")
    {
        State = new(stage, title, null, others) { Done = done };
        stay = new(Environment.TickCount64, announced: false);
        stay.Announce(Environment.TickCount64, stage == ShareStage.Sent ? Done : Problem);
    }
}
