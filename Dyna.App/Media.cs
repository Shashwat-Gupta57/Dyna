using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Dyna.App;

/// <summary>What is playing, and how to control it. A length of 0 means unknown, as for a live stream.</summary>
sealed record Media(string Title, string Artist, bool Playing)
{
    /// <summary>The app it comes from. One app may play several things.</summary>
    public string Source { get; init; } = "";
    /// <summary>The name Windows has for the app, or the program of the browser. For finding its window.</summary>
    public string App { get; init; } = "";
    /// <summary>The website of a browser tab, such as www.youtube.com, if the extension has told it.</summary>
    public string Site { get; init; } = "";
    /// <summary>The title of the browser tab, if the extension has told it.</summary>
    public string? Page { get; init; }
    /// <summary>It is in a little window above all others (picture in picture).</summary>
    public bool Floats { get; init; }
    public BitmapSource? Cover { get; init; }
    public Brush Tint { get; init; } = Brushes.White;
    public TimeSpan Position { get; init; }
    public TimeSpan Length { get; init; }
    public DateTimeOffset PositionAt { get; init; }
    public double Rate { get; init; } = 1;
    public Action? Previous { get; init; }
    public Action? Toggle { get; init; }
    public Action? Next { get; init; }
    public Action<TimeSpan>? Seek { get; init; }
    /// <summary>Plays the same one again and again, or no longer. Null if the app can't: see <see cref="AudioSources.Loop"/>.</summary>
    public Action<bool>? Loop { get; init; }
    public bool Looping { get; init; }
    /// <summary>A short video of a page that plays one after another, such as YouTube Shorts.</summary>
    public bool Short { get; init; }

    /// <summary>Apps report their position only now and then; in between it is counted on.</summary>
    public TimeSpan PositionNow(DateTimeOffset now)
    {
        var position = Playing && PositionAt.Year > 2000 ? Position + (now - PositionAt) * Rate : Position;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position > Length ? Length : position;
    }
}

/// <summary>Follows what apps tell Windows they are playing. VLC tells nothing, so its window is read instead.</summary>
sealed class Player(Action<IReadOnlyList<Media>> changed)
{
    GlobalSystemMediaTransportControlsSessionManager? manager;
    List<Session> sessions = [];
    readonly Lock gate = new();
    Vlc? vlc;
    BrowserTabs? tabs;
    string songs = "";
    int reading, polling, looking, settling;

    public async void Start()
    {
        tabs = new(Refresh);
        tabs.Start();
        Settings.Changed += Refresh; // short videos may come or go
        try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (COMException) { return; } // VLC still works
        manager.SessionsChanged += (_, _) => Follow();
        manager.CurrentSessionChanged += (_, _) => Refresh();
        Follow();
    }

    void Follow()
    {
        lock (gate)
        {
            List<Session> now;
            try { now = [.. manager!.GetSessions()]; }
            catch (COMException) { return; } // Windows is just starting it again
            foreach (var s in sessions)
            {
                s.MediaPropertiesChanged -= OnMedia;
                s.PlaybackInfoChanged -= OnPlayback;
                s.TimelinePropertiesChanged -= OnTimeline;
            }
            sessions = now;
            foreach (var s in sessions)
            {
                s.MediaPropertiesChanged += OnMedia;
                s.PlaybackInfoChanged += OnPlayback;
                s.TimelinePropertiesChanged += OnTimeline;
            }
        }
        Refresh();
    }

    void OnMedia(Session s, MediaPropertiesChangedEventArgs e) => Refresh();
    void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) => Refresh();
    void OnTimeline(Session s, TimelinePropertiesChangedEventArgs e) => Refresh();

    /// <summary>Looks whether VLC has changed. Returns at once.</summary>
    public void Poll()
    {
        if (Interlocked.Exchange(ref polling, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                var found = Vlc.Find();
                if (found == vlc) return;
                vlc = found;
                Refresh();
            }
            finally { polling = 0; }
        });
    }

    /// <summary>
    /// Looks whether another song is playing. Returns at once. Chrome signals a new song up to 20 seconds late, or not at all,
    /// while Windows can already tell its name.
    /// </summary>
    public void Look()
    {
        if (Interlocked.Exchange(ref looking, 1) == 1) return;
        Task.Run(async () =>
        {
            try
            {
                var now = string.Concat(await Each(async s =>
                {
                    var status = s.GetPlaybackInfo()?.PlaybackStatus;
                    var info = await s.TryGetMediaPropertiesAsync();
                    return $"{s.SourceAppUserModelId}\n{info?.Title}\n{info?.Artist}\n{status}\n";
                }));
                // A few more times after a change, because the cover and the length come later than the name.
                if (now != songs) (songs, settling) = (now, 5);
                if (settling > 0)
                {
                    settling--;
                    Refresh();
                }
            }
            finally { looking = 0; }
        });
    }

    async void Refresh()
    {
        int turn = Interlocked.Increment(ref reading);
        var playing = await Task.Run(Read);
        if (turn == reading) changed(playing); // otherwise something newer is being read
    }

    /// <summary>Everything that can be played, also what is paused. The one Windows prefers comes first.</summary>
    async Task<IReadOnlyList<Media>> Read()
    {
        string? preferred = null;
        try { preferred = manager?.GetCurrentSession()?.SourceAppUserModelId; }
        catch (COMException) { } // it is just closing
        var found = new List<Media>();
        foreach (var media in await Each(Read))
        {
            if (media is null) continue;
            var named = media with { Source = $"{media.Source} {found.Count(m => m.Source.StartsWith(media.Source + " "))}" };
            found.Insert(media.Source == preferred ? 0 : found.Count, named);
        }
        if (tabs?.Read() is { } told)
        {
            // Windows knows one tab of each browser at most, which is among these.
            found.RemoveAll(m => BrowserTabs.Covers(told, m));
            found.AddRange(BrowserTabs.Wanted(told.Playing, Settings.Current.ShortVideos));
        }
        if (vlc is { } v) found.Add(v.ToMedia());
        AudioFrom.Playing = [.. found.Select(AudioFrom.NameOf).Where(n => n.Length > 0).Distinct()];
        found.RemoveAll(AudioFrom.IsOff);
        return found;
    }

    /// <summary>
    /// Asks every player on a thread of its own. After waiting for an answer, above all for a cover, the code goes on in the thread
    /// that brought it, and from there Windows refuses the next player as "wrong thread" (0x8001010E).
    /// </summary>
    async Task<IEnumerable<T>> Each<T>(Func<Session, Task<T>> read)
    {
        List<Session> all;
        lock (gate) all = sessions;
        var answers = await Task.WhenAll(all.Select(session => Task.Run(async () =>
        {
            try { return (true, await read(session)); }
            catch (Exception e) when (e is COMException or InvalidOperationException) { return (false, default(T)!); } // the app closed meanwhile; another event follows
        })));
        return answers.Where(a => a.Item1).Select(a => a.Item2);
    }

    static async Task<Media?> Read(Session session)
    {
        // Before anything is waited for: see Each. Each of them may be missing while an app closes, above all after the PC wakes up.
        if (session.GetPlaybackInfo() is not { } playback || session.GetTimelineProperties() is not { } timeline || playback.Controls is not { } can) return null;
        var app = session.SourceAppUserModelId;
        var info = await session.TryGetMediaPropertiesAsync();
        if (info is null || string.IsNullOrEmpty(info.Title)) return null;
        var cover = await ReadCover(info.Thumbnail);
        return new(info.Title, info.Artist, playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
        {
            Source = app,
            App = app,
            Cover = cover,
            Tint = cover is null ? Brushes.White : TintOf(cover),
            Position = timeline.Position - timeline.StartTime,
            Length = timeline.EndTime - timeline.StartTime,
            PositionAt = timeline.LastUpdatedTime,
            Rate = playback.PlaybackRate ?? 1,
            Previous = can.IsPreviousEnabled ? Do(() => session.TrySkipPreviousAsync()) : null,
            Toggle = can.IsPlayPauseToggleEnabled || can.IsPauseEnabled || can.IsPlayEnabled ? Do(() => session.TryTogglePlayPauseAsync()) : null,
            Next = can.IsNextEnabled ? Do(() => session.TrySkipNextAsync()) : null,
            Seek = can.IsPlaybackPositionEnabled ? to => Do(() => session.TryChangePlaybackPositionAsync((to + timeline.StartTime).Ticks))() : null,
            Loop = can.IsRepeatEnabled ? on => Do(() => session.TryChangeAutoRepeatModeAsync(on ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None))() : null,
            Looping = playback.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track,
        };
    }

    static Action Do(Func<Windows.Foundation.IAsyncOperation<bool>> command) => async () =>
    {
        try { await command(); }
        catch (COMException) { } // the app closed meanwhile
    };

    internal static async Task<BitmapSource?> ReadCover(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            using var copy = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(copy);
            return Decode(copy.ToArray());
        }
        catch (Exception e) when (e is COMException or IOException) { return null; }
    }

    internal static BitmapSource? Decode(byte[] picture)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 120;
            image.StreamSource = new MemoryStream(picture);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or IOException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException) { return null; } // a picture from another app may be anything
    }

    /// <summary>The colour that stands out in the cover, made bright enough for a black background.</summary>
    internal static SolidColorBrush TintOf(BitmapSource cover)
    {
        var small = new FormatConvertedBitmap(new TransformedBitmap(cover, new ScaleTransform(16.0 / cover.PixelWidth, 16.0 / cover.PixelHeight)), PixelFormats.Bgr32, null, 0);
        var pixels = new byte[small.PixelWidth * small.PixelHeight * 4];
        small.CopyPixels(pixels, small.PixelWidth * 4, 0);
        double r = 0, g = 0, b = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int colourful = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) - Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            double weight = 1 + colourful * colourful / 100.0;
            (b, g, r) = (b + pixels[i] * weight, g + pixels[i + 1] * weight, r + pixels[i + 2] * weight);
        }
        double brightest = Math.Max(r, Math.Max(g, b));
        byte Bright(double sum) => brightest == 0 ? (byte)235 : (byte)(sum / brightest * 235);
        var brush = new SolidColorBrush(Color.FromRgb(Bright(r), Bright(g), Bright(b)));
        brush.Freeze();
        return brush;
    }
}

/// <summary>How loud the PC is playing right now.</summary>
static class Loudness
{
    static readonly MMDeviceEnumerator devices = new();
    static MMDevice? device;
    static string id = "";
    static long lookAgain;

    static MMDevice? Device()
    {
        if (Environment.TickCount64 < lookAgain) return device;
        // Headphones may have been connected.
        lookAgain = Environment.TickCount64 + 2000;
        device?.Dispose();
        device = null;
        if (devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out device)) id = device.ID;
        return device;
    }

    /// <summary>From 0 to 1. Only for the interface thread.</summary>
    public static double Now()
    {
        try { return Device()?.AudioMeterInformation.MasterPeakValue ?? 0; }
        catch (COMException) { return 0; } // just disconnected
    }

    /// <summary>Whether it is muted, and how loud it is set. Only for the interface thread.</summary>
    public static Speaker? Speaker()
    {
        try { return Device()?.AudioEndpointVolume is { } volume ? new(id, volume.Mute, volume.MasterVolumeLevelScalar) : null; }
        catch (COMException) { return null; } // just disconnected
    }
}

/// <summary>VLC's main window, named after what it plays.</summary>
readonly record struct Vlc(nint Window, string Title, bool Playing)
{
    static readonly SolidColorBrush Orange = Frozen(Color.FromRgb(0xFF, 0x95, 0x1A));
    static BitmapSource? icon;

    public static Vlc? Find()
    {
        if (Desktop.FindVlc() is not { } found) return null;
        int end = found.Title.LastIndexOf(" - "); // before its own name, which is translated
        return end <= 0 ? null : new(found.Window, Path.GetFileNameWithoutExtension(found.Title[..end]), IsHeard(found.Process));
    }

    static bool IsHeard(int process)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device)) return false;
            using (device)
            using (var sessions = device.AudioSessionManager.Sessions)
                for (int i = 0; i < sessions.Count; i++)
                {
                    using var session = sessions[i];
                    if (session.GetProcessID == process && session.State == AudioSessionState.AudioSessionStateActive) return true;
                }
        }
        catch (COMException) { } // the device was just disconnected
        return false;
    }

    public Media ToMedia()
    {
        var window = Window;
        return new(Title, "VLC", Playing)
        {
            Source = "VLC",
            App = "vlc.exe",
            Cover = icon ??= ReadIcon(window),
            Tint = Orange,
            Previous = () => Desktop.SendMediaKey(window, 12),
            Toggle = () => Desktop.SendMediaKey(window, 14),
            Next = () => Desktop.SendMediaKey(window, 11),
        };
    }

    static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    static BitmapSource? ReadIcon(nint window)
    {
        if (Desktop.ProgramOf(window) is not { } path) return null;
        using var read = System.Drawing.Icon.ExtractIcon(path, 0, 128);
        if (read is null) return null;
        var image = Imaging.CreateBitmapSourceFromHIcon(read.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        image.Freeze();
        return image;
    }
}
