using System.IO;
using System.Text.Json;

namespace Dyna.App;

/// <summary>How a call ended for the user.</summary>
enum CallEnd { Missed, Declined, Answered, Made }

/// <summary>A call that is over: who, in which app, when it began.</summary>
sealed record PastCall(string App, string Name, DateTimeOffset At, CallEnd How);

/// <summary>
/// The calls Dyna has seen, newest first, for the recent calls island. Only names, apps and times, kept on this PC
/// (<c>%LOCALAPPDATA%\Dyna\recent-calls.json</c>) and removed with Dyna.
/// </summary>
sealed class CallHistory
{
    const int Most = 50;
    internal static string File { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "recent-calls.json");
    readonly List<PastCall> calls;
    (string App, string Name, DateTimeOffset At, bool Rang, bool Talked)? now;
    bool declined;

    CallHistory(List<PastCall> calls) => this.calls = calls;

    public IReadOnlyList<PastCall> All => calls;

    public static CallHistory Load()
    {
        try { return new(JsonSerializer.Deserialize<List<PastCall>>(System.IO.File.ReadAllText(File)) ?? []); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new([]); }
    }

    /// <summary>The call that rings now was declined by the user, not missed.</summary>
    public void Declined() => declined = true;

    /// <summary>Told the current call, or null, many times a second. Returns the call that has just ended, which is kept.</summary>
    public PastCall? Track(Call? call, DateTimeOffset at)
    {
        if (call is not null)
        {
            if (now is not { } going) now = (call.App, call.Name, at, call.Stage == CallStage.Ringing, call.Stage == CallStage.Talking);
            // While it rings, WhatsApp may say "Unknown number", and only later who it is.
            else now = going with { Name = call.Name.Length > 0 ? call.Name : going.Name, Rang = going.Rang || call.Stage == CallStage.Ringing, Talked = going.Talked || call.Stage == CallStage.Talking };
            return null;
        }
        if (now is not { } over) return null;
        var past = new PastCall(over.App, over.Name, over.At, over.Talked ? over.Rang ? CallEnd.Answered : CallEnd.Made : declined ? CallEnd.Declined : CallEnd.Missed);
        (now, declined) = (null, false);
        calls.Insert(0, past);
        if (calls.Count > Most) calls.RemoveRange(Most, calls.Count - Most);
        Save();
        return past;
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(calls));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next call tries again
    }
}
