using System.Collections.Concurrent;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>Where calls come from: the call windows of an app, or a call in a web page.</summary>
interface ICalls
{
    Call? Current { get; }
    void Do(CallAct act);
    /// <summary>Presses what is at this place of its live picture. False when there is nothing to press.</summary>
    bool PressAt(System.Windows.Point at, bool really);
    void Tick(long now, bool isOn);
    void Stop();
    /// <summary>The calling app's process, whose own ring a ringtone mutes; 0 for a browser, which also plays other tabs.</summary>
    int AppProcess => 0;
}

/// <summary>
/// WhatsApp Web's calls, told by the browser extension (<c>calls.js</c>), which also presses the page's buttons. The desktop app keeps its page
/// closed to other programs, the web page doesn't.
/// </summary>
sealed class WebCalls : ICalls
{
    /// <param name="Answered">In the time of <see cref="Environment.TickCount64"/>: from the time the page shows, or from when it was answered.</param>
    sealed record Known(string Name, CallStage Stage, bool IsVideo, bool CanShare, string Status, bool CanMute, bool Muted, bool Camera, bool Sharing, long Answered, Action<string> Send)
    {
        public BitmapSource? Photo { get; init; }
        public WebFilm Film { get; init; } = new();
    }

    public static WebCalls Instance { get; } = new();
    readonly ConcurrentDictionary<string, Known> calls = new();
    /// <summary>The browsers with the extension, whether WhatsApp Web is open and signed in there, and whether its messages come as notifications.</summary>
    readonly ConcurrentDictionary<string, (Action<object> Send, bool WhatsApp, bool Notices)> browsers = new();
    readonly ConcurrentDictionary<string, (string? Program, bool CanShow)> programs = new();
    /// <summary>Who called last in each tab. The page tells of a picture only when its address changes, so not again when the same person calls again.</summary>
    readonly ConcurrentDictionary<string, (string Name, BitmapSource Photo)> faces = new();
    bool isOn = true;

    /// <summary>Told by the extension, on any thread. The key is that of the browser and the tab.</summary>
    public void Update(string key, JsonElement call, Action<string> send)
    {
        if (call.ValueKind != JsonValueKind.Object)
        {
            calls.TryRemove(key, out _);
            return;
        }
        string Text(string name) => call.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()![..Math.Min(value.GetString()!.Length, 100)] : "";
        bool Is(string name) => call.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
        calls.TryGetValue(key, out var before);
        var stage = Text("stage") == "ringing" ? CallStage.Ringing : CallStage.Talking;
        var status = Text("status");
        long now = Environment.TickCount64, answered = before?.Answered ?? 0;
        if (stage == CallStage.Talking && CallLayout.Duration(status) is { } shown)
        {
            long since = now - (long)shown.TotalMilliseconds;
            if (answered == 0 || Math.Abs(since - answered) > 1500) answered = since; // it shows whole seconds
        }
        else if (stage == CallStage.Talking && status.Length == 0 && answered == 0) answered = now;
        else if (stage == CallStage.Ringing) answered = 0;
        calls[key] = new(Text("name"), stage, Is("video"), Is("canShare"), status, Is("canMute"), Is("muted"), Is("camera"), Is("sharing"), answered, send) { Photo = before?.Photo ?? (faces.TryGetValue(key, out var face) && face.Name.Length > 0 && face.Name == Text("name") ? face.Photo : null), Film = before?.Film ?? new() };
    }

    /// <summary>A picture of the other side's video, decoded here, on the thread of the browser's pipe.</summary>
    public void Frame(string key, byte[] jpeg)
    {
        if (calls.TryGetValue(key, out var known) && WebFilm.Decode(jpeg) is { } frame) known.Film.Take(frame);
    }

    public void Photo(string key, BitmapSource? photo)
    {
        if (!calls.TryGetValue(key, out var known)) return;
        calls[key] = known with { Photo = photo };
        if (photo is not null) faces[key] = (known.Name, photo);
    }

    public void Browser(string browser, Action<object> send) => browsers[browser] = (send, false, false);

    /// <summary>Which browser it is, and whether its extension can bring a tab to the front.</summary>
    public void Program(string browser, string? program, bool canShow) => programs[browser] = (program, canShow);

    /// <summary>The browsers in which WhatsApp Web is open.</summary>
    public IEnumerable<WhatsAppLink.Tab> OpenTabs => browsers.Where(b => b.Value.WhatsApp).Select(b => new WhatsAppLink.Tab(b.Key, programs.TryGetValue(b.Key, out var p) ? p.Program : null, p.CanShow));

    /// <summary>Its tab of WhatsApp Web comes to the front. Returns the browser's program, or null when it has gone.</summary>
    public string? Show(string browser, string page)
    {
        if (!browsers.TryGetValue(browser, out var known) || !programs.TryGetValue(browser, out var its)) return null;
        known.Send(new { type = "webshow", url = page });
        return its.Program;
    }

    /// <summary>On any thread.</summary>
    public event Action? BrowsersChanged;

    public void HasWhatsApp(string browser, bool open = true, bool notices = true)
    {
        if (!browsers.TryGetValue(browser, out var known) || (known.WhatsApp, known.Notices) == (open, notices)) return;
        browsers[browser] = (known.Send, open, notices);
        BrowsersChanged?.Invoke();
    }

    /// <summary>Whether WhatsApp Web is open in a browser that has the extension, other than this one.</summary>
    public bool IsInBrowser(string except) => browsers.Any(b => b.Key != except && b.Value.WhatsApp);

    /// <summary>And its messages come from there too, so that nothing is missed without Dyna's own.</summary>
    public bool TellsInBrowser(string except) => browsers.Any(b => b.Key != except && b.Value is { WhatsApp: true, Notices: true });

    /// <summary>Calls someone by the name they have in WhatsApp, through WhatsApp Web. False when no browser has the extension.</summary>
    public bool Dial(string name, bool video)
    {
        if (name.Length == 0) return false;
        if (browsers.Values.OrderByDescending(b => b.WhatsApp).Select(b => b.Send).FirstOrDefault() is { } send) send(new { type = "webdial", name, video });
        // No browser has the extension running: the default browser opens WhatsApp Web, and the extension there calls.
        else return Open("https://web.whatsapp.com/#dyna-call=" + Uri.EscapeDataString(name));
        return true;
    }

    /// <summary>Opens an address in the default browser. Another one in tests, which must not open anything.</summary>
    internal Func<string, bool> Open { get; set; } = address =>
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    };

    /// <summary>The browser has gone, with its tabs.</summary>
    public void Gone(string browser)
    {
        programs.TryRemove(browser, out _);
        if (browsers.TryRemove(browser, out var known) && known.WhatsApp) BrowsersChanged?.Invoke();
        foreach (var key in calls.Keys.Where(k => k.StartsWith(browser))) calls.TryRemove(key, out _);
    }

    Known? Now => isOn ? calls.Values.OrderBy(c => c.Stage == CallStage.Ringing).FirstOrDefault() : null;

    /// <summary>A video call shows its video while pictures of it come; before, and when the other side's camera is off, it is a voice call.</summary>
    public Call? Current => Now is not { } c ? null
        : new("WhatsApp", c.Name, c.IsVideo && (c.Stage == CallStage.Ringing || c.Film.IsComing), c.Stage, c.CanMute, c.CanMute ? c.Muted : null, c.Stage == CallStage.Talking && c.Answered > 0 && !IsWaiting(c) ? c.Answered : null, true)
        {
            Photo = c.Photo, HasCamera = c.Camera, IsSharing = c.Sharing, CanShare = c.CanShare, Film = c.Stage == CallStage.Talking ? c.Film : null,
            Status = c.Stage == CallStage.Talking && IsWaiting(c) ? char.ToUpper(c.Status[0]) + c.Status[1..] : null,
        };

    /// <summary>Words in place of the time, such as "Connecting...".</summary>
    static bool IsWaiting(Known c) => c.Status.Length > 0 && CallLayout.Duration(c.Status) is null;

    public void Do(CallAct act)
    {
        var what = act switch { CallAct.Accept => "accept", CallAct.Decline => "decline", CallAct.End => "end", CallAct.Mute => "mute", CallAct.Camera => "camera", CallAct.Share => "share", CallAct.Show => "show", _ => null };
        if (what is not null) Now?.Send(what);
    }

    public bool PressAt(System.Windows.Point at, bool really) => false;

    public void Tick(long now, bool isOn) => this.isOn = isOn;

    public void Stop() { }
}

/// <summary>Pictures of a call's video, shown in the island's image as they come. They are kept only until the next one.</summary>
sealed class WebFilm
{
    System.Windows.Controls.Image? shown;
    long lastAt;

    /// <summary>Pictures came within the last 3 seconds.</summary>
    public bool IsComing => Environment.TickCount64 - Interlocked.Read(ref lastAt) < 3000;

    public void Show(System.Windows.Controls.Image image) => shown = image;

    public void Take(BitmapSource frame)
    {
        Interlocked.Exchange(ref lastAt, Environment.TickCount64);
        var image = shown;
        image?.Dispatcher.BeginInvoke(() => image.Source = frame);
    }

    public static BitmapSource? Decode(byte[] jpeg)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new System.IO.MemoryStream(jpeg);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or System.IO.IOException or NotSupportedException or System.IO.FileFormatException or ArgumentException or InvalidOperationException) { return null; }
    }
}
