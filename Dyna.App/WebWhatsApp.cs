using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Dyna.App;

/// <summary>
/// WhatsApp Web, kept running by Dyna in a window nobody sees, so that calls ring and notifications come without a browser. Only when switched on
/// (<see cref="Settings.WhatsAppBackground"/>), because it takes a few hundred MB. It uses Edge's WebView2, signs in once with the phone, and runs
/// the browser extension's <c>calls.js</c>, which here talks to Dyna through <c>dynaHost</c>.
/// </summary>
sealed class WebWhatsApp
{
    /// <summary>InBrowser: not running, as WhatsApp Web is open in a browser, and both would ring.</summary>
    public enum State { Off, Starting, SignIn, Ready, Failed, InBrowser }

    const string Key = "wv.", Address = "https://web.whatsapp.com/";
    /// <summary>For its notifications in Dyna, which have no app in Windows.</summary>
    public const string AppId = "dyna.whatsapp";
    /// <summary>Where it stays signed in. Another one in tests.</summary>
    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "whatsapp");
    static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The same words in the setup, the question after an update, and the settings.</summary>
    public const string Explanation = "Dyna can keep WhatsApp Web running in the background, in a window you never see, so that WhatsApp calls ring in the island and its notifications come, even when your browser is closed. You can also make calls from Dyna with it.";

    public static WebWhatsApp Instance { get; } = new();
    Window? window;
    WebView2? view;
    bool shown, calling, talking, creating;
    long lastElsewhere = Environment.TickCount64; // a browser gets the time to say what it has, also after Dyna's own start

    public State Now { get; private set; }
    /// <summary>Its window comes up when the code has to be scanned. Not in tests.</summary>
    internal bool ShowsToSignIn { get; set; } = true;
    /// <summary>On the window thread.</summary>
    public event Action? Changed;
    /// <summary>
    /// WebView2 only tells of notifications the page makes itself (<c>new Notification</c>). Those given to the service worker, as WhatsApp does for
    /// calls, it would show in a box of its own at the bottom right of the screen (seen on 2026-12-24), so they are sent here instead.
    /// </summary>
    const string TakeNotices = """
        ServiceWorkerRegistration.prototype.showNotification = function (title, options) {
          dynaHost.post({ notice: { title: String(title), text: String(options?.body ?? ''), call: !!options?.data?.callId } });
          return Promise.resolve();
        };
        """;

    /// <summary>
    /// WhatsApp Web keeps a switch of its own for messages. Started the first time without the permission, it puts it off for good, while its sounds
    /// and calls are on (seen on 2026-12-25). So it is put on here, as WhatsApp's own button does, but only once: who puts it off later means it.
    /// </summary>
    const string TurnOn = """
        (async () => {
          if (globalThis.dynaNotices || localStorage.getItem('dynaNotices')) return;
          globalThis.dynaNotices = true;
          for (let i = 0; i < 60; i++) {
            try {
              const mute = require('WAWebMuteCollection').MuteCollection;
              if (mute.isGlobalSettingsRestored()) {
                const was = mute.getGlobalNotificationsEnabled();
                mute.setGlobalNotifications(true);
                mute.setGlobalNotificationsEnabled(true);
                mute.setGlobalGroupNotificationsEnabled(true);
                localStorage.setItem('dynaNotices', '1');
                return dynaHost.post({ notes: `web notices: they were ${was ? 'on' : 'off'}, and are on` });
              }
            } catch { }
            await new Promise(done => setTimeout(done, 1000));
          }
          dynaHost.post({ notes: 'web notices: no switch found' });
        })()
        """;

    /// <summary>A notification of WhatsApp Web, with its title and text. On the window thread.</summary>
    public event Action<string, string>? Notified;

    /// <summary>Its browser and the browser's helpers, for the memory and processor they use.</summary>
    public int BrowserProcess { get; private set; }

    /// <summary>A page that is loaded anew is gone for a moment, and takes some seconds until it is ready.</summary>
    const int Patience = 20_000;

    /// <summary>What it should become: running, resting for the browser, off, or null for as it is.</summary>
    internal static State? Next(State now, bool wanted, bool inBrowser, bool busy, long sinceElsewhere) =>
        !wanted ? now == State.Off ? null : State.Off
        : inBrowser ? now == State.InBrowser || busy ? null : State.InBrowser
        : now is State.Off or State.InBrowser && sinceElsewhere >= Patience ? State.Starting : null;

    /// <summary>Runs it while it is wanted and no browser does the same.</summary>
    public void Tick(long now)
    {
        if (creating) return;
        bool inBrowser = WebCalls.Instance.TellsInBrowser(except: Key);
        if (inBrowser) lastElsewhere = now;
        if (Next(Now, Settings.Current.WhatsAppBackground, inBrowser, shown || calling, now - lastElsewhere) is not { } next) return;
        if (next == State.Starting) Start();
        else Stop(next);
    }

    public async void Start()
    {
        if (Now is not (State.Off or State.Failed or State.InBrowser)) return;
        creating = true;
        Set(State.Starting);
        try
        {
            // Far off the screen, never in front, nowhere in the taskbar or Alt+Tab; shown only to sign in.
            window = new Window { Title = "WhatsApp in Dyna", Width = 1000, Height = 760, Left = -32000, Top = 0, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.ToolWindow, ResizeMode = ResizeMode.CanResize };
            window.Closing += (_, e) => { if (Now is not (State.Off or State.InBrowser)) { e.Cancel = true; Hide(); } }; // closing it only puts it away
            window.Content = view = new WebView2();
            window.Show();
            // So that a call rings at once, also while the window is out of sight; and its sound may start, as nobody ever clicks in this page
            // (Dyna's Accept is a script's click, which doesn't count, and a call stayed in Connecting without it, seen on 2026-12-22).
            var options = new CoreWebView2EnvironmentOptions("--disable-features=CalculateNativeWinOcclusion --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --autoplay-policy=no-user-gesture-required");
            var environment = await CoreWebView2Environment.CreateAsync(null, Folder, options);
            await view.EnsureCoreWebView2Async(environment);
            var core = view.CoreWebView2;
            BrowserProcess = (int)core.BrowserProcessId;
            core.PermissionRequested += (_, e) =>
            {
                bool whatsApp = Uri.TryCreate(e.Uri, UriKind.Absolute, out var from) && from.Host == "web.whatsapp.com";
                if (whatsApp && e.PermissionKind is CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera or CoreWebView2PermissionKind.Notifications) e.State = CoreWebView2PermissionState.Allow;
            };
            core.NotificationReceived += (_, e) =>
            {
                e.Handled = true; // Dyna shows it, not Windows
                e.Notification.ReportShown();
                Notified?.Invoke(e.Notification.Title, e.Notification.Body.Trim());
            };
            core.NewWindowRequested += (_, e) =>
            {
                // Links open in the default browser, not in here.
                e.Handled = true;
                if (e.Uri.StartsWith("https://")) Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true })?.Dispose();
            };
            core.WebMessageReceived += (_, e) => Take(e.WebMessageAsJson);
            core.ProcessFailed += (_, _) => Set(State.Failed);
            await core.AddScriptToExecuteOnDocumentCreatedAsync("globalThis.dynaHost = { post: m => chrome.webview.postMessage(m), listen: f => chrome.webview.addEventListener('message', e => f(e.data)) };\n" + TakeNotices + "\n" + Script());
            // WhatsApp asks for it only after a click on its own hint, which nobody sees, and until then it shows nothing.
            await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, Address, CoreWebView2PermissionState.Allow);
            WebCalls.Instance.BrowsersChanged -= FitSoon;
            WebCalls.Instance.BrowsersChanged += FitSoon;
            WebCalls.Instance.Browser(Key, message => Post(JsonSerializer.Serialize(message)));
            core.Navigate(Address);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Set(State.Failed);
        }
        finally { creating = false; }
    }

    /// <summary>Everything ends: its window, its browser and its calls. It stays signed in for the next time.</summary>
    public void Stop(State to = State.Off)
    {
        if (Now == to) return;
        Set(to);
        WebCalls.Instance.Gone(Key);
        view?.Dispose();
        window?.Close();
        (window, view, BrowserProcess, shown, calling, talking) = (null, null, 0, false, false, false);
    }

    /// <summary>To sign in, or to look at it.</summary>
    public void Show()
    {
        if (window is null) return;
        shown = true;
        Fit();
        var area = SystemParameters.WorkArea;
        (window.Left, window.Top) = (area.Left + (area.Width - window.Width) / 2, area.Top + (area.Height - window.Height) / 2);
        window.ShowInTaskbar = true;
        window.Activate();
    }

    void Hide()
    {
        if (window is null) return;
        shown = false;
        (window.Left, window.ShowInTaskbar) = (-32000, false);
        Fit();
    }

    /// <summary>Signed in, out of sight and no call: then it may give its memory back.</summary>
    internal static bool Rests(State now, bool shown, bool calling) => now == State.Ready && !shown && !calling;

    /// <summary>WebView2's low memory level drops caches and lets go of what isn't used. Its scripts run on as before (measured), so calls still ring.</summary>
    void Fit()
    {
        if (Now is State.Off or State.Failed or State.InBrowser || view?.CoreWebView2 is not { } core) return;
        var level = Rests(Now, shown, calling) ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
        if (core.MemoryUsageTargetLevel != level) core.MemoryUsageTargetLevel = level;
        core.IsMuted = !talking && WebCalls.Instance.IsInBrowser(except: Key); // it runs only for the messages then, and the browser rings
    }

    /// <summary>From any thread.</summary>
    void FitSoon() => view?.Dispatcher.BeginInvoke(Fit);

    /// <summary>
    /// Its page fills up again while it rests, and the low level only works at the moment it is set. So now and then its rubbish is collected
    /// (which frees memory), and the level is set anew (which mostly moves what is left out of RAM).
    /// </summary>
    public async void Tidy()
    {
        if (!Rests(Now, shown, calling) || view?.CoreWebView2 is not { } core) return;
        try
        {
            await core.CallDevToolsProtocolMethodAsync("HeapProfiler.collectGarbage", "{}");
            if (!Rests(Now, shown, calling)) return; // a call came
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { } // it ended meanwhile
    }

    void Set(State state)
    {
        Now = state;
        Fit();
        Changed?.Invoke();
    }

    void Post(string json)
    {
        if (view?.CoreWebView2 is { } core) view.Dispatcher.BeginInvoke(() => core.PostWebMessageAsJson(json));
    }

    /// <summary>What the page tells: the same as the extension's messages.</summary>
    void Take(string json)
    {
        try
        {
            using var message = JsonDocument.Parse(json);
            var m = message.RootElement;
            if (m.ValueKind != JsonValueKind.Object) return;
            if (m.TryGetProperty("state", out var state))
            {
                Set(state.GetString() switch { "ready" => State.Ready, "sign in" => State.SignIn, _ => Now == State.Ready ? State.Ready : State.Starting });
                if (Now == State.SignIn && !shown && ShowsToSignIn) Show(); // the code has to be scanned with the phone
                if (Now == State.Ready)
                {
                    WebCalls.Instance.HasWhatsApp(Key);
                    _ = view?.CoreWebView2.ExecuteScriptAsync(TurnOn);
                    if (shown) Hide();
                }
            }
            if (m.TryGetProperty("frame", out var frame) && frame.GetString() is { Length: < 400_000 } data) WebCalls.Instance.Frame(Key, Convert.FromBase64String(data));
            if (m.TryGetProperty("notes", out var notes) && notes.GetString() is { Length: < 20_001 } text) CallWindows.NoteWeb(text);
            if (m.TryGetProperty("dialed", out var dialed) && dialed.ValueKind == JsonValueKind.False) Show(); // to be finished by hand
            if (m.TryGetProperty("notice", out var notice))
                Tell(notice.GetProperty("title").GetString() ?? "", (notice.GetProperty("text").GetString() ?? "").Trim(), notice.GetProperty("call").ValueKind == JsonValueKind.True);
            if (m.TryGetProperty("call", out var call))
            {
                calling = call.ValueKind == JsonValueKind.Object;
                talking = calling && call.TryGetProperty("stage", out var stage) && stage.GetString() == "talking";
                if (calling) called = Environment.TickCount64;
                Fit();
                WebCalls.Instance.Update(Key, call, what => Post(JsonSerializer.Serialize(new { what })));
                if (m.TryGetProperty("photo", out var photo) && photo.GetString() is { } address) Load(address);
            }
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException) { } // not what the script sends
    }

    long called = long.MinValue / 2; // when the page last told of a call

    /// <summary>A call has its own island. Its notification is for when that doesn't come: calls are switched off, or the page isn't understood.</summary>
    async void Tell(string title, string text, bool isCall)
    {
        long since = Environment.TickCount64 - 5000;
        if (isCall && Settings.Current.Calls)
        {
            await Task.Delay(2500);
            if (called >= since || Now == State.Off) return;
        }
        Notified?.Invoke(title, text);
    }

    string? photoAddress;
    System.Windows.Media.Imaging.BitmapSource? face; // from there

    /// <summary>The caller's picture, from WhatsApp's own servers, only into memory.</summary>
    async void Load(string address)
    {
        if (!address.StartsWith("https://")) return;
        if (address == photoAddress)
        {
            if (face is not null) WebCalls.Instance.Photo(Key, face); // another call of the same person
            return;
        }
        (photoAddress, face) = (address, null);
        try
        {
            var loaded = Player.Decode(await web.GetByteArrayAsync(address));
            if (address != photoAddress) return; // somebody else by now
            WebCalls.Instance.Photo(Key, face = loaded);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { photoAddress = null; }
    }

    static string Script()
    {
        using var stream = typeof(WebWhatsApp).Assembly.GetManifestResourceStream("Browser/calls.js")!;
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>Runs a script in its page and returns its answer as JSON, for tests.</summary>
    internal async Task<string> Ask(string script) => view?.CoreWebView2 is { } core ? await core.ExecuteScriptAsync(script) : "null";

    /// <summary>The memory and processor time of its browser and every helper the browser started.</summary>
    public (long Bytes, TimeSpan Processor) Usage() => BrowserProcess == 0 ? default : Desktop.UsageOfTree(BrowserProcess);
}
