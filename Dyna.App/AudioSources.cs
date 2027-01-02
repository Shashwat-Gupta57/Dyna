namespace Dyna.App;

/// <summary>Which audio islands there are: one for each app that plays, in the order they came. Times are in milliseconds.</summary>
sealed class AudioSources
{
    sealed class Item(Media media)
    {
        /// <summary>Keeps the source it came with, also when the same song is told by another one.</summary>
        public Media Media = media;
        public string Reported = media.Source;
        public readonly Presence Presence = new();
        public bool Exists = true, Here, Hidden, Introduced;
        /// <summary>Dyna itself plays it again, and the end it is waiting for is the next one.</summary>
        public bool Loops, Waiting;
        public long Came;
        /// <summary>Its window is on screen. Null until somebody has looked.</summary>
        public bool? Seen;
        /// <summary>How many times in a row it has looked otherwise.</summary>
        public int Differs;
        /// <summary>Wanted although its window is seen.</summary>
        public bool Asked;
        /// <summary>Its island is there.</summary>
        public bool Out;
    }

    /// <summary>Only what plays in a window that isn't seen has an island.</summary>
    bool onlyUnseen;

    readonly List<Item> items = [];

    /// <summary>There is something to play, even if it is paused or hidden.</summary>
    public bool Any => items.Any(i => i.Exists);

    /// <summary>Also those whose island is hidden, or has left.</summary>
    public List<Media> All => [.. items.Where(i => i.Exists).Select(i => i.Media)];

    /// <summary>It goes on by itself after a pause, so its island comes back without expanding.</summary>
    public void Resume(string source, long now)
    {
        if (items.Find(i => i.Media.Source == source) is not { } item) return;
        item.Presence.Bring(now);
        item.Introduced = true;
    }

    /// <param name="now">Everything apps report at this moment, the one Windows prefers first.</param>
    public void Report(IReadOnlyList<Media> now)
    {
        foreach (var item in items) item.Exists = now.Any(m => m.Source == item.Reported);
        foreach (var media in now)
        {
            var known = items.Find(i => i.Reported == media.Source)
                // First Windows told of the song, and now the browser's extension does: it is still the same island.
                ?? items.Find(i => !i.Exists && i.Media.Title == media.Title);
            if (known is null) items.Add(new(media));
            else (known.Media, known.Reported, known.Exists) = (media with { Source = known.Media.Source }, media.Source, true);
        }
        foreach (var item in items.Where(i => i.Exists)) Loop(item);
    }

    /// <summary>Most apps can't loop, but jump to a position. For those, Dyna jumps back to the start just before the end.</summary>
    static void Loop(Item item)
    {
        if (item.Media.Loop is { } itself)
        {
            if (item.Loops) itself(true); // the browser's extension has come, which does it better
            item.Loops = false;
            return;
        }
        if (item.Media is not { Seek: not null, Length.TotalSeconds: > 5 }) return;
        item.Media = item.Media with
        {
            Looping = item.Loops,
            Loop = on =>
            {
                item.Loops = item.Waiting = on;
                item.Media = item.Media with { Looping = on };
            },
        };
    }

    /// <summary>Jumps back where something that Dyna loops is about to end.</summary>
    public void Rewind(DateTimeOffset now)
    {
        foreach (var item in items.Where(i => i.Loops && i.Exists && i.Media.Seek is not null))
        {
            var left = item.Media.Length - item.Media.PositionNow(now);
            if (left.TotalSeconds > 3) item.Waiting = item.Media.Playing || item.Waiting;
            // Once only, or an app that tells a wrong position would never get on.
            else if (item.Waiting && left.TotalSeconds < 0.6)
            {
                item.Waiting = false;
                item.Media.Seek!(TimeSpan.Zero);
                if (!item.Media.Playing) item.Media.Toggle?.Invoke(); // it was faster, and has stopped at the end
            }
        }
    }

    /// <summary>Looks where the windows are. Has to be done every half a second.</summary>
    /// <param name="isSeen">Whether the window of this can be seen, given whether it was. Null when that doesn't matter.</param>
    public void Look(Func<Media, bool, bool>? isSeen)
    {
        onlyUnseen = isSeen is not null;
        foreach (var item in items)
        {
            if (isSeen is null)
            {
                (item.Seen, item.Differs, item.Asked) = (null, 0, false);
                continue;
            }
            bool seen = isSeen(item.Media, item.Seen == true);
            item.Differs = seen == item.Seen ? 0 : item.Differs + 1;
            // Not for a window that only passes by. A tab may say its new title a second after its window has it.
            if (item.Seen is not null && item.Differs < (seen ? 2 : 3)) continue;
            (item.Seen, item.Differs) = (seen, 0);
            if (!seen) item.Asked = false;
        }
    }

    /// <summary>The ones to show.</summary>
    /// <param name="mouseOn">The source whose island the mouse is on.</param>
    public List<Media> Tick(string? mouseOn, long now)
    {
        foreach (var item in items)
        {
            bool here = item.Presence.IsHere(item.Exists, item.Exists && item.Media.Playing, mouseOn == item.Media.Source, now);
            if (here && !item.Here) item.Came = now;
            if (!here) item.Hidden = item.Introduced = false;
            item.Here = here;
            item.Out = here && !item.Hidden && (!onlyUnseen || item.Seen == false || item.Asked || item.Out && mouseOn == item.Media.Source);
        }
        items.RemoveAll(i => !i.Exists && !i.Here);
        return [.. items.Where(i => i.Out).OrderBy(i => i.Came).Select(i => i.Media)];
    }

    /// <summary>One that has not been shown expanded yet, a moment after it came.</summary>
    public string? Introduce(long now)
    {
        var item = items.Where(i => i.Out && !i.Introduced && now - i.Came >= 700).MinBy(i => i.Came);
        if (item is null) return null;
        item.Introduced = true;
        return item.Media.Source;
    }

    /// <summary>Until it stops, or is asked for.</summary>
    public void Hide(string source)
    {
        if (items.Find(i => i.Media.Source == source) is { } item) (item.Hidden, item.Out, item.Asked) = (true, false, false);
    }

    /// <summary>Brings back what is hidden, or else what was paused long ago. Returns the one to expand.</summary>
    public string? Bring(long now)
    {
        var hidden = items.Where(i => i.Here && i.Hidden).ToList();
        foreach (var item in hidden) item.Hidden = false;
        var wanted = hidden.FirstOrDefault() ?? items.Where(i => i.Here).MinBy(i => i.Came) ?? items.Find(i => i.Exists);
        if (wanted is null) return null;
        wanted.Presence.Bring(now);
        wanted.Introduced = wanted.Asked = true;
        return wanted.Media.Source;
    }
}
