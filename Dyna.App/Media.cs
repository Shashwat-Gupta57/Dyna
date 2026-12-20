using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Dyna.App;

/// <summary>What is playing, and how to control it. A length of 0 means unknown, as for a live stream.</summary>
sealed record Media(string Title, string Artist, bool Playing)
{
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

    /// <summary>Apps report their position only now and then; in between it is counted on.</summary>
    public TimeSpan PositionNow(DateTimeOffset now)
    {
        var position = Playing && PositionAt.Year > 2000 ? Position + (now - PositionAt) * Rate : Position;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position > Length ? Length : position;
    }
}

/// <summary>Follows what apps tell Windows they are playing. VLC tells nothing, so its window is read instead.</summary>
sealed class Player(Action<Media?> changed)
{
    GlobalSystemMediaTransportControlsSessionManager? manager;
    List<Session> sessions = [];
    readonly Lock gate = new();
    Vlc? vlc;
    int reading, polling;

    public async void Start()
    {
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
            foreach (var s in sessions)
            {
                s.MediaPropertiesChanged -= OnMedia;
                s.PlaybackInfoChanged -= OnPlayback;
                s.TimelinePropertiesChanged -= OnTimeline;
            }
            sessions = [.. manager!.GetSessions()];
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

    async void Refresh()
    {
        int turn = Interlocked.Increment(ref reading);
        Media? media;
        try { media = await Task.Run(Read); }
        catch (Exception e) when (e is COMException or InvalidOperationException) { return; } // the app closed meanwhile; another event follows
        if (turn == reading) changed(media); // otherwise something newer is being read
    }

    async Task<Media?> Read()
    {
        static bool Plays(Session s) => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        var current = manager?.GetCurrentSession();
        List<Session> all;
        lock (gate) all = sessions;
        var playing = current is not null && Plays(current) ? current : all.FirstOrDefault(Plays);
        if (playing is null && vlc is { Playing: true } v) return v.ToMedia();
        return (playing ?? current) is { } session ? await Read(session) : vlc?.ToMedia();
    }

    static async Task<Media?> Read(Session session)
    {
        var info = await session.TryGetMediaPropertiesAsync();
        if (info is null || string.IsNullOrEmpty(info.Title) || session.GetPlaybackInfo() is not { } playback) return null;
        var timeline = session.GetTimelineProperties();
        var can = playback.Controls;
        var cover = await ReadCover(info.Thumbnail);
        return new(info.Title, info.Artist, playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
        {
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
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 120;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or IOException or NotSupportedException or FileFormatException or ArgumentException) { return null; } // a picture from another app may be anything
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
    static long lookAgain;

    /// <summary>From 0 to 1. Only for the interface thread.</summary>
    public static double Now()
    {
        try
        {
            if (Environment.TickCount64 >= lookAgain)
            {
                // Headphones may have been connected.
                lookAgain = Environment.TickCount64 + 2000;
                device?.Dispose();
                device = null;
                devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out device);
            }
            return device?.AudioMeterInformation.MasterPeakValue ?? 0;
        }
        catch (COMException) { return 0; } // just disconnected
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
