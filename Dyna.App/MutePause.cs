namespace Dyna.App;

/// <param name="Volume">From 0 to 1. It stays what it was while muted.</param>
readonly record struct Speaker(string Id, bool Muted, double Volume);

/// <summary>
/// The mute button pauses what plays, and pressed again it goes on: only what was paused this way, and only with the button.
/// Turning the volume up also ends muting in Windows, but then the volume changes as well. Times are in milliseconds.
/// </summary>
sealed class MutePause
{
    const int Settling = 150 /* the volume may change a moment after the muting */, Answer = 2000 /* for an app to pause */;

    /// <summary>When each was paused, and whether the app has said so since.</summary>
    readonly Dictionary<string, (long At, bool Seen)> paused = [];
    Speaker? before;
    (long At, double Volume)? ended;

    /// <param name="louder">The key that turns the volume up is being pressed. At full volume nothing else tells it.</param>
    /// <param name="all">Everything that can be played.</param>
    /// <returns>What has to be switched between playing and paused now.</returns>
    public List<Media> Tick(Speaker? now, bool louder, IReadOnlyList<Media> all, long time)
    {
        foreach (var media in all)
            if (!media.Playing && paused.TryGetValue(media.Source, out var p)) paused[media.Source] = p with { Seen = true };

        var last = before;
        before = now;
        if (now is not { } speaker || last is not { } old || speaker.Id != old.Id)
        {
            // Other headphones or speakers have a muting of their own.
            paused.Clear();
            ended = null;
            return [];
        }

        if (speaker.Muted && !old.Muted)
        {
            // Pressed again at once, what was paused before has not gone on yet.
            ended = null;
            // A volume that is drawn down to nothing is muted as well, but that isn't the button.
            if (speaker.Volume != old.Volume || speaker.Volume == 0) return [];
            var playing = all.Where(m => m.Playing && m.Toggle is not null && !paused.ContainsKey(m.Source)).ToList();
            foreach (var media in playing) paused[media.Source] = (time, false);
            return playing;
        }
        if (!speaker.Muted && old.Muted) ended = (time, old.Volume);
        if (ended is not { } end) return [];
        if (louder || speaker.Volume != end.Volume)
        {
            paused.Clear();
            ended = null;
            return [];
        }
        if (time - end.At < Settling) return [];

        var again = all.Where(m => m.Toggle is not null && paused.TryGetValue(m.Source, out var p)
            // Playing now: either the user has started it meanwhile, or the app has not answered to the pausing yet.
            && (!m.Playing || !p.Seen && time - p.At < Answer)).ToList();
        paused.Clear();
        ended = null;
        return again;
    }
}
