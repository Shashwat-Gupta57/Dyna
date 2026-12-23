using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using Windows.Data.Xml.Dom;

namespace Dyna.App;

enum CallStage { Ringing, Talking }

/// <summary>Show gives WhatsApp's window, Hide takes it away again. Outputs, Full and Status are for the island itself.</summary>
enum CallAct { Accept, Decline, Mute, Camera, Share, Outputs, Show, Hide, Full, End, Status }

/// <param name="Muted">Null when the app doesn't say.</param>
/// <param name="Since">When it was answered, in the time of <see cref="Environment.TickCount64"/>. Null when that isn't known, such as for a call made from here.</param>
/// <param name="HasWindow">There is a window that can be shown.</param>
sealed record Call(string App, string Name, bool IsVideo, CallStage Stage, bool CanMute, bool? Muted, long? Since, bool HasWindow)
{
    public System.Windows.Media.Imaging.BitmapSource? Photo { get; init; }
    public bool HasCamera { get; init; }
    public bool IsSharing { get; init; }
    /// <summary>Where the video is.</summary>
    public nint Window { get; init; }
    /// <summary>WhatsApp's own window is there at the moment, so the island isn't.</summary>
    public bool IsShown { get; init; }
    /// <summary>There is a question in its window.</summary>
    public bool Asks { get; init; }
    /// <summary>What the app says in place of the time, such as "Connecting..." or "Reconnecting...". Null while the time runs.</summary>
    public string? Status { get; init; }
    /// <summary>The video as pictures, for a call without a window of its own, such as WhatsApp Web's.</summary>
    public WebFilm? Film { get; init; }
    /// <summary>It has a way to share the screen.</summary>
    public bool CanShare { get; init; } = true;
}

/// <summary>What the parts of a call window are. They are told by their names in the program, which are the same in every language.</summary>
/// <param name="Offscreen">There, but not seen at the moment.</param>
/// <param name="Inside">The names of the parts inside, for a button.</param>
readonly record struct CallPart(string Id, string Type, string Text, bool Offscreen, bool? Checked, string[] Inside)
{
    /// <summary>In pixels, from the corner of the window.</summary>
    public System.Windows.Rect At { get; init; }
    public bool CanPress => !Offscreen && Type is "Button" or "CheckBox" or "RadioButton" or "SplitButton" or "ComboBox" or "Hyperlink" or "MenuItem";

    /// <summary>What is pressed by a click there. A question lies over the rest, and the small ones are in front.</summary>
    public static int? Under(IReadOnlyList<CallPart> parts, System.Windows.Point at) =>
        parts.Index().Where(p => p.Item.CanPress && p.Item.At.Contains(at)).OrderBy(p => p.Item.At.Width * p.Item.At.Height).Select(p => (int?)p.Index).FirstOrDefault();
}

/// <summary>How to read the call window of WhatsApp. The numbers are those of the parts.</summary>
readonly record struct CallLayout(string Name, CallStage Stage, bool IsVideo, int? Accept, int? Decline, int? End, int? Mute, bool? Muted)
{
    /// <summary>What is written on the buttons, which changes when they are switched.</summary>
    public string MuteText { get; init; } = "";
    public string CameraText { get; init; } = "";
    public bool IsSharing { get; init; }
    /// <summary>What to share is being chosen.</summary>
    public bool IsChoosing { get; init; }
    /// <summary>It asks something, such as whether to start a video, or to share the sound too.</summary>
    public bool Asks { get; init; }
    /// <summary>Where the app shows the time of the call, or words while it connects. Empty when its window doesn't show it.</summary>
    public string Status { get; init; } = "";
    /// <summary>Words in place of the time: not connected (yet, or again).</summary>
    public bool IsWaiting => Status.Length > 0 && !Status.Any(char.IsDigit);

    /// <summary>The time the app shows, such as 0:05, 00:05 or 1:02:03.</summary>
    public static TimeSpan? Duration(string status) =>
        Regex.Match(status.Trim(), @"^(?:(\d+):)?(\d{1,2}):(\d{2})$") is { Success: true } m
            ? new TimeSpan(m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : null;

    static readonly string[] signs = ["ConvoName", "CallType", "CallerTextBlock", "NewEndCallButton", "IncomingCallText", "PeerName", "CalleeName", "ParticipantNameLabel", "CompactMuteButton"];
    public static IReadOnlyList<string> Signs => signs;
    static readonly string[] names = ["ConvoName", "CallerTextBlock", "PeerName", "CalleeName", "ParticipantNameLabel", "ParticipantNameLabelFadeOut"];
    /// <summary>Parts that only a video has.</summary>
    static readonly Regex films = new("^(VideoGrid|MainStream|PipStream|PipVideo|DominantSpeaker|ScreenShareReceiver|ScreenShareMain|GroupVideo|GroupParticipantVideo|ReconnectingIconVideo)");
    /// <summary>Buttons in the window that have nothing to do with answering.</summary>
    static readonly Regex others = new("^(New|Mic|Video|Voice|Compact|Warning|Bug|Coex|Screen|Close|Minimize|Maximize|Restore|Lobby|Settings|Stop|Cancel|Chevron)", RegexOptions.IgnoreCase);

    /// <summary>Null when it isn't a call, or when it can't be told how to answer it or end it.</summary>
    public static CallLayout? Read(IReadOnlyList<CallPart> parts)
    {
        if (!parts.Any(p => signs.Contains(p.Id))) return null;
        int? Find(params string[] ids) => parts.Index().Where(p => ids.Contains(p.Item.Id) && !p.Item.Offscreen).Select(p => (int?)p.Index).FirstOrDefault();
        var name = names.SelectMany(n => parts.Where(p => p.Id == n)).Select(p => Plain(p.Text)).FirstOrDefault(t => t.Length > 0) ?? "";
        // While it rings, a voice call has a button that only those have.
        bool video = parts.Any(p => p.Id == "CallType") ? !parts.Any(p => p.Id == "VoiceOnlyMicMuteBUtton" && !p.Offscreen) : parts.Any(p => p.Id is "VideoGrid" or "MainStreamView" or "CalleeName" or "PipStreamView" && !p.Offscreen);
        // Its small window, which it has when another one was clicked, has no button to hang up, and shows the one to mute only under the mouse.
        var end = Find("NewEndCallButton");
        if (end is not null || parts.Any(p => p.Id == "CallerTextBlock"))
        {
            int? mute = Find("NewMicMuteButton") ?? parts.Index().Where(p => p.Item.Id is "MicMuteButton" or "CompactMuteButton").Select(p => (int?)p.Index).FirstOrDefault();
            return new(name, CallStage.Talking, video || parts.Any(p => films.IsMatch(p.Id) && (!p.Offscreen || p.Id.StartsWith("Reconnecting"))), null, null, end, mute, mute is { } m ? parts[m].Checked : null)
            {
                MuteText = mute is { } t ? parts[t].Text : "", CameraText = parts.FirstOrDefault(p => p.Id == "NewVideoMuteButton").Text ?? "",
                // Its button is switched on as soon as one is asked what to share. Only then is there another one to stop.
                Status = Plain(parts.FirstOrDefault(p => p.Id == "CallStatusText").Text ?? ""),
                IsSharing = parts.Any(p => p.Id == "StopSharingButton"), IsChoosing = parts.Any(p => p.Id == "NewScreenShareButton" && p.Checked == true) && !parts.Any(p => p.Id == "StopSharingButton"),
                Asks = parts.Any(p => !p.Offscreen && (p.Id == "RequestText" || p.Type == "Window")),
            };
        }
        var buttons = parts.Index().Where(p => p.Item is { Type: "Button", Offscreen: false } && !others.IsMatch(p.Item.Id)).ToList();
        int? accept = null, decline = null;
        foreach (var (index, button) in buttons)
            if (button.Id.StartsWith("Accept") || button.Id.StartsWith("Join") || button.Inside.Any(i => i.StartsWith("AcceptCall")) || CallWords.Accept.IsMatch(button.Text)) accept ??= index;
            else if (button.Id.StartsWith("Reject") || button.Id.StartsWith("Decline") || button.Id.StartsWith("Ignore") || CallWords.Decline.IsMatch(button.Text)) decline ??= index;
        // WhatsApp has the one to decline right after the one to accept (seen in 2.2649).
        if (decline is null && accept is { } first && buttons.Any(b => b.Index == first && b.Item.Inside.Any(i => i.StartsWith("AcceptCall")))) decline = buttons.Where(b => b.Index > first).Select(b => (int?)b.Index).FirstOrDefault();
        // With two of them, one tells the other.
        if (buttons.Count == 2)
        {
            accept ??= decline is { } d ? buttons.First(b => b.Index != d).Index : null;
            decline ??= accept is { } a ? buttons.First(b => b.Index != a).Index : null;
        }
        return accept is null || decline is null ? null : new(name, CallStage.Ringing, video, accept, decline, null, null, null);
    }

    /// <summary>The call is over, and WhatsApp still shows with whom it was: no button of a call is left, and where the time was are words.</summary>
    public static bool IsEnd(IReadOnlyList<CallPart> parts) =>
        !parts.Any(p => p.Id is "NewEndCallButton" or "NewMicMuteButton" or "MicMuteButton" or "CompactMuteButton")
        && parts.Any(p => p.Id is "CallStatusText" or "InitialCallState" && p.Text.Length > 0 && !p.Text.Any(char.IsDigit));

    /// <summary>Without the marks for the direction of writing, which are not seen.</summary>
    static string Plain(string text) => string.Concat(text.Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)).Trim();
}

/// <summary>How to read Telegram's call window (Qt). Its parts have only their kind as a name, the same for every button, so their words tell them apart.</summary>
static class TelegramLayout
{
    // shortcut: the words of Telegram in English (answering also in CallWords' other languages); add others when someone uses Telegram in one.
    static readonly Regex end = new(@"^(end call|hang ?up|cancel)$", RegexOptions.IgnoreCase), video = new("video", RegexOptions.IgnoreCase),
        share = new("screencast|share screen", RegexOptions.IgnoreCase), over = new(@"^(hanging up|call ended|declined|busy|call failed)", RegexOptions.IgnoreCase);
    const string Button = "Ui::CallButton", Label = "Ui::RpWindow.class Ui::RpWidget.class Ui::FlatLabel";

    /// <summary>The large round buttons, without the small ones on them that choose a camera or the speakers.</summary>
    static bool IsButton(CallPart p) => p is { Type: "Button", Offscreen: false } && p.Id.EndsWith(Button) && !p.Id.EndsWith($"{Button}.class {Button}");

    public static bool HasSigns(IReadOnlyList<CallPart> parts) => parts.Any(p => p.Id.EndsWith(Button));

    /// <summary>A large round button.</summary>
    public static bool IsRound(CallPart p) => IsButton(p);

    /// <summary>The round picture of the caller.</summary>
    public static bool IsPhoto(CallPart p) => p.Type == "Group" && p.Id.EndsWith("Ui::RpWindow.class Ui::RpWidget.class Ui::RpWidget") && p.At.Width >= 100 && Math.Abs(p.At.Width - p.At.Height) < 2;

    public static CallLayout? Read(IReadOnlyList<CallPart> parts)
    {
        // The first is who calls, the second how far the call is, or its time.
        var name = parts.FirstOrDefault(p => p.Type == "Text" && p.Id.EndsWith(Label)).Text?.Trim() ?? "";
        var buttons = parts.Index().Where(p => IsButton(p.Item)).ToList();
        int? Find(Regex words) => buttons.Where(b => words.IsMatch(b.Item.Text)).Select(b => (int?)b.Index).FirstOrDefault();
        int? accept = Find(CallWords.Accept), decline = Find(CallWords.Decline), stop = Find(end), mute = Find(CallWords.Unmute) ?? Find(CallWords.Mute);
        if (accept is not null && decline is not null) return new(name, CallStage.Ringing, false, accept, decline, null, null, null);
        if (stop is null) return null;
        // shortcut: a video of the other side isn't recognised yet, only one's own camera; find its part in the window when someone makes a video call.
        return new(name, CallStage.Talking, false, null, null, stop, mute, mute is { } m && CallWords.Unmute.IsMatch(parts[m].Text) ? true : null)
        {
            MuteText = mute is { } t ? parts[t].Text : "", CameraText = Find(video) is { } c ? parts[c].Text : "",
            Status = parts.Where(p => p.Type == "Text" && p.Id.EndsWith(Label)).Skip(1).FirstOrDefault().Text?.Trim() ?? "",
        };
    }

    /// <summary>It says so for a moment, before its window goes.</summary>
    public static bool IsEnd(IReadOnlyList<CallPart> parts) => parts.Any(p => p.Type == "Text" && p.Id.EndsWith(Label) && over.IsMatch(p.Text.Trim()));

    /// <summary>The button for mute, camera or sharing.</summary>
    public static int? ButtonFor(CallAct act, IReadOnlyList<CallPart> parts)
    {
        var words = act switch { CallAct.Mute => new Regex("mute", RegexOptions.IgnoreCase), CallAct.Camera => video, _ => share };
        return parts.Index().Where(p => IsButton(p.Item) && words.IsMatch(p.Item.Text)).Select(p => (int?)p.Index).FirstOrDefault();
    }
}

/// <summary>An app whose call windows are taken over, and how they are read.</summary>
/// <param name="IsWindow">By its class and title: one that may be of a call.</param>
/// <param name="ButtonFor">The button for mute, camera or sharing.</param>
/// <param name="ShowsToShare">Its call window has to be there while what to share is chosen. Telegram asks in a window of its own.</param>
/// <param name="SharingBySight">Whether it shares is seen only on its button, which is filled while it does (Telegram's keeps its name).</param>
/// <param name="StartId">Its id in the Start menu: for its icon, and to open it.</param>
/// <param name="MovesAway">Its hidden window is also moved off the screen. Qt stops telling what is in a window there, so Telegram's stays in its place, see-through.</param>
sealed record CallApp(string Name, string Process, Func<string, bool> IsProgram, Func<string, string, bool> IsWindow, Func<IReadOnlyList<CallPart>, CallLayout?> Read,
    Func<IReadOnlyList<CallPart>, bool> IsEnd, Func<IReadOnlyList<CallPart>, bool> HasSigns, Func<CallPart, bool> IsPhoto, Func<CallAct, IReadOnlyList<CallPart>, int?> ButtonFor, bool MovesAway = true, bool ShowsToShare = true, bool SharingBySight = false, string StartId = "")
{
    public static IReadOnlyList<CallApp> All => [WhatsApp, Telegram];

    public static readonly CallApp WhatsApp = new("WhatsApp", "WhatsApp.Root", p => p.Contains(@"\5319275A.WhatsAppDesktop_", StringComparison.OrdinalIgnoreCase),
        (type, _) => type == "WinUIDesktopWin32WindowClass", CallLayout.Read, CallLayout.IsEnd, parts => parts.Any(p => CallLayout.Signs.Contains(p.Id)), p => p.Id == "AvatarPicture",
        (act, parts) =>
        {
            // The first while it is seen, or else the second.
            var (first, second) = act switch { CallAct.Mute => ("NewMicMuteButton", "MicMuteButton"), CallAct.Camera => ("NewVideoMuteButton", ""), _ => ("StopSharingButton", "NewScreenShareButton") };
            int? Seek(Func<CallPart, bool> wanted) => parts.Index().Where(p => wanted(p.Item)).Select(p => (int?)p.Index).FirstOrDefault();
            return Seek(p => p.Id == first && !p.Offscreen) ?? (second.Length > 0 ? Seek(p => p.Id == second) : null);
        }, StartId: "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App");

    /// <summary>Telegram Desktop. Its call window is titled with the caller's name, its main window with "Telegram".</summary>
    public static readonly CallApp Telegram = new("Telegram", "Telegram", p => Path.GetFileName(p).Equals("Telegram.exe", StringComparison.OrdinalIgnoreCase),
        (type, title) => type.StartsWith("Qt") && type.EndsWith("QWindowIcon") && !title.StartsWith("Telegram"), TelegramLayout.Read, TelegramLayout.IsEnd, TelegramLayout.HasSigns, TelegramLayout.IsPhoto, TelegramLayout.ButtonFor, MovesAway: false, ShowsToShare: false, SharingBySight: true, StartId: "Telegram.TelegramDesktop");
}

static class CallWords
{
    public static readonly Regex Unmute = new(@"^unmute|^turn on (the )?mic", RegexOptions.IgnoreCase), Mute = new(@"^mute|^turn off (the )?mic", RegexOptions.IgnoreCase),
        Off = new(@"^(turn off|stop)\b", RegexOptions.IgnoreCase), On = new(@"^(turn on|start)\b", RegexOptions.IgnoreCase);
    public static readonly Regex Accept = new(@"\b(accept|answer|annehmen|accepter|aceptar|aceitar|atender|accetta|rispondi|join)\b|स्वीकार|принять|ответить", RegexOptions.IgnoreCase),
        Decline = new(@"\b(decline|reject|ignore|hang ?up|ablehnen|refuser|rechazar|recusar|rifiuta)\b|अस्वीकार|отклонить", RegexOptions.IgnoreCase);

    /// <summary>The numbers of the buttons that answer and decline, for the notification of a call that comes in. Null for any other.</summary>
    public static (int Accept, int Decline)? InNotification(string description)
    {
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(description);
            if (!xml.DocumentElement.GetAttribute("scenario").Equals("incomingCall", StringComparison.OrdinalIgnoreCase)) return null;
            // Those that send a typed text are not among the buttons Dyna can press, and the others are in a menu.
            var buttons = xml.GetElementsByTagName("action").Cast<XmlElement>().Where(a => a.GetAttribute("hint-inputId").Length == 0 && a.GetAttribute("placement").Length == 0).ToList();
            int Find(string style, Regex words) =>
                buttons.FindIndex(b => b.GetAttribute("hint-buttonStyle").Equals(style, StringComparison.OrdinalIgnoreCase)) is >= 0 and var styled ? styled
                : buttons.FindIndex(b => words.IsMatch(b.GetAttribute("content")) || words.IsMatch(Regex.Replace(b.GetAttribute("arguments"), "[^a-zA-Z]|(?<=[a-z])(?=[A-Z])", " ")));
            int decline = Find("Critical", Decline), accept = Find("Success", Accept);
            if (buttons.Count == 2) (accept, decline) = (accept < 0 && decline >= 0 ? 1 - decline : accept, decline < 0 && accept >= 0 ? 1 - accept : decline);
            return accept < 0 || decline < 0 || accept == decline ? null : (accept, decline);
        }
        catch (Exception e) when (e is COMException or ArgumentException or NullReferenceException) { return null; }
    }
}

/// <summary>
/// WhatsApp and Telegram have no way for other programs to answer their calls, so the call window is hidden and its buttons are pressed there.
/// It is hidden only while there are buttons that Dyna has found. Whatever isn't understood stays, or comes back, as WhatsApp made it.
/// </summary>
sealed class CallWindows : ICalls
{
    const int Away = -20_000, Look = 250, PhotoTime = 4000, Undecided = 1500, Settled = 500, Between = 1500, Connecting = 4000 /* there are no buttons for a moment after answering */, NoAnswer = 3000;

    sealed class Window(nint window, long since)
    {
        public readonly long Since = since;
        public bool IsHidden = Desktop.IsBoxHidden(window); // left so by a Dyna that was killed
        public long? CallAt; // when it was last understood as a call
        public bool IsOther, IsWanted /* shown by the user */;
        public (int X, int Y)? Place; // where WhatsApp had put it
        public (int Width, int Height) Full; // the size of its large form
        public string? MuteText, CameraText; // while both were still as at the beginning
        public bool IsVideo, IsOver /* hung up from here */, HasTalked, IsEnding, AsksToShare, WasChoosing, Asked, HasCamera, IsSharing, SharesBySight;
        public long NextSight;
        public bool? Muted;
        public nint Before; // what was in front when it was shown
        public string Notes = "";
    }

    readonly Dictionary<nint, Window> windows = [];
    readonly WinEvent onShow;
    readonly Func<string, bool> isCalling;
    readonly CallApp app;
    nint[] hooks = [];
    int process;
    public int AppProcess => process;
    long nextProcess, nextLook, answered;
    volatile bool looking;
    volatile State? state;
    (string Name, System.Windows.Media.Imaging.BitmapSource? Picture, int Sum) photo; // kept when another window comes for the same call
    readonly ITaskbarList? taskbar = Taskbar();

    sealed record State(nint Window, CallLayout Layout, List<AutomationElement> Elements, List<CallPart> Parts, bool HasCamera);
    string caller = ""; // of the call that rang, as its window may call them something else later

    /// <param name="isCalling">Whether a program is one whose calls are taken over. Another one in tests.</param>
    /// <param name="app">WhatsApp, unless another is given.</param>
    public CallWindows(Func<string, bool>? isCalling = null, CallApp? app = null)
    {
        this.app = app ?? CallApp.WhatsApp;
        this.isCalling = isCalling ?? this.app.IsProgram;
        onShow = (_, _, window, what, child, _, _) => { if (what == 0 && child == 0) Came(window); };
    }

    public Call? Current => state is not { } s ? null
        : new(app.Name, s.Layout.Name, s.Layout.IsVideo, s.Layout.Stage, s.Layout.Mute is not null, s.Layout.Muted, s.Layout.Stage == CallStage.Talking && answered > 0 && !s.Layout.IsWaiting ? answered : null, true)
        { Photo = photo.Name == s.Layout.Name ? photo.Picture : null, HasCamera = s.HasCamera, IsSharing = s.Layout.IsSharing, Asks = s.Layout.Asks, Status = s.Layout is { Stage: CallStage.Talking, IsWaiting: true, Status: var words } ? char.ToUpper(words[0]) + words[1..] : null, Window = s.Window, IsShown = windows.TryGetValue(s.Window, out var known) && known.IsWanted };

    /// <summary>Only for the window thread.</summary>
    public void Tick(long now, bool isOn)
    {
        if (!isOn) { Stop(); return; }
        if (now >= nextProcess)
        {
            nextProcess = now + 2000;
            Follow();
        }
        if (process == 0 || now < nextLook || looking) return;
        nextLook = now + Look;
        Read(now);
    }

    /// <summary>Is told at once when WhatsApp shows a window, so that it can be hidden before it is seen.</summary>
    void Follow()
    {
        int found = 0;
        foreach (var p in Process.GetProcessesByName(app.Process))
            using (p)
                if (Desktop.ProgramOf(p.Id) is { } program && isCalling(program)) found = p.Id;
        if (found == process) return;
        Unhook();
        (process, state, answered) = (found, null, 0);
        windows.Clear();
        if (found == 0) return;
        // Those that are there already, except one of a call, are its ordinary windows.
        hooks = [SetWinEventHook(0x8002 /* show */, 0x8002, 0, onShow, found, 0, 0), SetWinEventHook(0x8018 /* uncloaked */, 0x8018, 0, onShow, found, 0, 0)];
    }

    void Unhook()
    {
        foreach (nint hook in hooks) UnhookWinEvent(hook);
        hooks = [];
    }

    void Came(nint window)
    {
        if (!app.IsWindow(ClassOf(window), TitleOf(window))) return;
        long now = Environment.TickCount64;
        if (!windows.TryGetValue(window, out var known)) windows[window] = known = new(window, now);
        if (known.IsOther || known.IsWanted) return;
        Hide(window, known, true);
        nextLook = 0;
    }

    /// <summary>Off the screen too, because Windows' animation for a new window shows it even when it is see-through. Not for every app: see <see cref="CallApp.MovesAway"/>.</summary>
    void Hide(nint window, Window known, bool hide)
    {
        GetWindowRect(window, out var now);
        bool isAway = now.Left <= Away / 2;
        if (known.IsHidden == hide && isAway == (hide && app.MovesAway)) return;
        known.IsHidden = hide;
        if (hide)
        {
            Desktop.HideBox(window, true);
            Unlist(true);
            if (isAway || !app.MovesAway) return;
            known.Place = (now.Left, now.Top); // it may have been put somewhere else since
            Move(Away, now.Top);
        }
        else
        {
            if (isAway) Move(known.Place?.X ?? 100, known.Place?.Y ?? 100);
            Desktop.HideBox(window, false);
            Unlist(false);
        }

        // Neither in the taskbar nor in Alt+Tab, where Windows would still show a picture of it.
        void Unlist(bool away)
        {
            const int Tool = 0x80, App = 0x40000;
            int style = GetWindowLongW(window, -20);
            SetWindowLongW(window, -20, away ? (style | Tool) & ~App : style & ~Tool);
            try { if (away) taskbar?.DeleteTab(window); else taskbar?.AddTab(window); }
            catch (COMException) { } // the taskbar is restarting
        }

        void Move(int x, int y) => SetWindowPos(window, 0, x, y, 0, 0, 0x4000 /* doesn't wait for WhatsApp */ | 0x0015 /* keep size and order, no activate */);
    }

    async void Read(long now)
    {
        looking = true;
        try
        {
            var open = Open();
            foreach (var gone in windows.Keys.Except(open).ToList()) windows.Remove(gone);
            State? found = null;
            foreach (var window in open)
            {
                if (!windows.TryGetValue(window, out var known)) windows[window] = known = new(window, now);
                if (known.IsOther) continue;
                var reading = Task.Run(() => PartsOf(window));
                // An app that doesn't answer gets its window back: nothing may stay hidden that Dyna doesn't understand.
                if (await Task.WhenAny(reading, Task.Delay(NoAnswer)) != reading)
                {
                    if (windows.ContainsKey(window)) Hide(window, known, false);
                    known.IsOther = true;
                    continue;
                }
                var (parts, elements) = reading.Result;
                if (!windows.ContainsKey(window)) continue; // closed or switched off meanwhile
                Note(known, parts);
                // It stays as it is until WhatsApp takes it away. If it was a mistake, the next look finds the call again.
                if (known.HasTalked && app.IsEnd(parts))
                {
                    if (known.IsOver) PostMessageW(window, 0x0010 /* close */, 0, 0);
                    continue;
                }
                var layout = app.Read(parts);
                if (known.IsOver && layout is not { Stage: CallStage.Ringing }) continue;
                known.IsOver = false; // the next call, in the same window
                long age = Environment.TickCount64 - known.Since;
                if (layout is { } call)
                {
                    known.CallAt = Environment.TickCount64;
                    if (call.Stage == CallStage.Ringing) (caller, known.IsVideo) = (call.Name, call.IsVideo);
                    else
                    {
                        // While it rings, WhatsApp may say "Unknown number", and only later who it is.
                        if (call.Name.Length == 0) call = call with { Name = caller };
                        if (photo.Name == caller) photo.Name = call.Name;
                        caller = call.Name;
                    }
                    if (call.Stage == CallStage.Talking)
                    {
                        known.HasTalked |= call.End is not null;
                        if (app.SharingBySight)
                        {
                            if (Environment.TickCount64 >= known.NextSight && app.ButtonFor(CallAct.Share, parts) is { } share)
                            {
                                known.NextSight = Environment.TickCount64 + 1000;
                                var other = parts.Index().Where(p => p.Index != share && p.Index != call.End && p.Item.At.Width > 60 && TelegramLayout.IsRound(p.Item)).Select(p => (int?)p.Index).LastOrDefault();
                                if (await Task.Run(() => IsFilled(window, parts[share].At, other is { } o ? parts[o].At : null)) is { } filled) known.SharesBySight = filled;
                            }
                            call = call with { IsSharing = known.SharesBySight };
                        }
                        Learn(known, call);
                        call = call with { Muted = known.Muted, IsSharing = known.IsSharing, IsVideo = call.IsVideo || known.IsVideo || known.HasCamera };
                    }
                    Grow(window, known, call);
                    // Decided, one way or the other.
                    if (known.AsksToShare && (call.IsSharing || known.WasChoosing && !call.IsChoosing)) PutAway(window, known);
                    known.WasChoosing = call.IsChoosing;
                    // A question can be answered in the island where its window is seen there, or else in its own window.
                    if (call.Asks && !known.Asked && !call.IsVideo) ShowIt(window, known);
                    known.Asked = call.Asks;
                    // It may load a moment after the window has come.
                    if (call.Stage == CallStage.Ringing && age < PhotoTime || photo.Name != call.Name)
                    {
                        int picture = call.Stage == CallStage.Ringing ? parts.FindIndex(p => app.IsPhoto(p)) : -1;
                        var (seen, sum) = picture < 0 ? default : await Task.Run(() => PhotoIn(window, elements[picture]));
                        if (photo.Name != call.Name || seen is not null && sum != photo.Sum) photo = (call.Name, seen, sum);
                    }
                    found ??= new(window, call, elements, parts, known.HasCamera);
                    Hide(window, known, !known.IsWanted);
                }
                else if (known.CallAt is { } before && Environment.TickCount64 - before < Connecting)
                {
                    if (Environment.TickCount64 - before < Between && state?.Window == window) found ??= state;
                }
                else if (known.CallAt is null && parts.Count > 3 && age > Settled && !app.HasSigns(parts))
                {
                    known.IsOther = true;
                    Hide(window, known, false);
                }
                else if (age > Undecided) Hide(window, known, false);
            }
            if (found is null) (answered, caller) = (0, "");
            else if (found.Layout.Stage == CallStage.Talking)
            {
                // The app's own time: it starts once the call is connected, not when it was answered.
                long at = Environment.TickCount64;
                if (CallLayout.Duration(found.Layout.Status) is { } shown)
                {
                    long since = at - (long)shown.TotalMilliseconds;
                    if (answered == 0 || Math.Abs(since - answered) > 1500) answered = since; // it shows whole seconds
                }
                else if (found.Layout.Status.Length == 0 && answered == 0 && state?.Layout.Stage == CallStage.Ringing) answered = at;
            }
            state = found;
        }
        finally { looking = false; }
    }

    List<nint> Open()
    {
        var open = new List<nint>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out int id);
            if (id == process && IsWindowVisible(window) && app.IsWindow(ClassOf(window), TitleOf(window))) open.Add(window);
            return true;
        }, 0);
        return open;
    }

    static (List<CallPart> Parts, List<AutomationElement> Elements) PartsOf(nint window)
    {
        var parts = new List<CallPart>();
        var elements = new List<AutomationElement>();
        try
        {
            var request = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
            foreach (var property in new[] { AutomationElement.AutomationIdProperty, AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.IsOffscreenProperty, TogglePattern.ToggleStateProperty, AutomationElement.BoundingRectangleProperty }) request.Add(property);
            GetWindowRect(window, out var place);
            using (request.Activate())
                foreach (AutomationElement one in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var type = one.Cached.ControlType.ProgrammaticName["ControlType.".Length..];
                    string[] inside = type == "Button" ? [.. one.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(i => i.Cached.AutomationId).Where(i => i.Length > 0)] : [];
                    parts.Add(new(one.Cached.AutomationId, type, one.Cached.Name, one.Cached.IsOffscreen, one.GetCachedPropertyValue(TogglePattern.ToggleStateProperty, true) is ToggleState s ? s == ToggleState.On : null, inside) { At = one.Cached.BoundingRectangle is { IsEmpty: false } at ? new(at.X - place.Left, at.Y - place.Top, at.Width, at.Height) : default });
                    elements.Add(one);
                    if (parts.Count > 400) break; // no call window is that large
                }
            GetWindowRect(window, out var then);
            if ((place.Left, place.Top) != (then.Left, then.Top)) parts = [.. parts.Select(p => p with { At = default })]; // it has been moved meanwhile
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { } // it is just opening or closing
        return (parts, elements);
    }

    /// <summary>WhatsApp doesn't hand it over, so Windows draws the hidden window in memory, and only the picture is cut out. It isn't saved.</summary>
    static (System.Windows.Media.Imaging.BitmapSource?, int) PhotoIn(nint window, AutomationElement picture)
    {
        try
        {
            GetWindowRect(window, out var before);
            var at = picture.Current.BoundingRectangle;
            GetWindowRect(window, out var place);
            if (at.IsEmpty || at.Width < 20 || at.Height < 20 || (before.Left, before.Top) != (place.Left, place.Top)) return default; // it is just being moved
            using var all = new System.Drawing.Bitmap(place.Right - place.Left, place.Bottom - place.Top, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var to = System.Drawing.Graphics.FromImage(all))
            {
                nint context = to.GetHdc();
                bool drawn = PrintWindow(window, context, 2 /* also what the graphics card has drawn */);
                to.ReleaseHdc(context);
                if (!drawn) return default;
            }
            var part = System.Drawing.Rectangle.Intersect(new((int)at.X - place.Left, (int)at.Y - place.Top, (int)at.Width, (int)at.Height), new(0, 0, all.Width, all.Height));
            if (part.Width < 20 || part.Height < 20) return default;
            var bits = all.LockBits(part, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                var pixels = new int[part.Width * part.Height];
                for (int y = 0; y < part.Height; y++) Marshal.Copy(bits.Scan0 + y * bits.Stride, pixels, y * part.Width, part.Width);
                // All in one colour: nothing has been drawn there yet.
                if (pixels.AsSpan().IndexOfAnyExcept(pixels[pixels.Length / 2]) < 0 || pixels.Distinct().Count() < 12) return default;
                var sum = new HashCode();
                foreach (int pixel in pixels) sum.Add(pixel);
                var image = System.Windows.Media.Imaging.BitmapSource.Create(part.Width, part.Height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, pixels, part.Width * 4);
                image.Freeze();
                return (image, sum.ToHashCode());
            }
            finally { all.UnlockBits(bits); }
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException or ExternalException) { return default; }
    }

    /// <summary>
    /// Whether a round button is filled with white, as a switched-on one is in Telegram, and not only its icon: compared with another button, which is not,
    /// because a video may be behind them. The window is drawn in memory for it, and nothing is kept. Null when it can't be drawn.
    /// </summary>
    static bool? IsFilled(nint window, System.Windows.Rect button, System.Windows.Rect? usual)
    {
        try
        {
            GetWindowRect(window, out var place);
            using var all = new System.Drawing.Bitmap(place.Right - place.Left, place.Bottom - place.Top, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var to = System.Drawing.Graphics.FromImage(all))
            {
                nint context = to.GetHdc();
                bool drawn = PrintWindow(window, context, 2 /* also what the graphics card has drawn */);
                to.ReleaseHdc(context);
                if (!drawn) return null;
            }
            double? Light(System.Windows.Rect at)
            {
                // The circle, without the words under it.
                int light = 0, seen = 0;
                for (double y = at.Top; y < at.Top + at.Height * 0.78; y += 2)
                    for (double x = at.Left; x < at.Right; x += 2)
                        if (x >= 0 && y >= 0 && x < all.Width && y < all.Height)
                        {
                            var c = all.GetPixel((int)x, (int)y);
                            seen++;
                            if (c.R + c.G + c.B > 3 * 200) light++;
                        }
                return seen < 50 ? null : (double)light / seen;
            }
            if (Light(button) is not { } share) return null;
            var other = usual is { } u ? Light(u) : null;
            return share > (other ?? 0.08) + 0.15;
        }
        catch (Exception e) when (e is ArgumentException or ExternalException or InvalidOperationException) { return null; }
    }

    static ITaskbarList? Taskbar()
    {
        try
        {
            var list = (ITaskbarList)Activator.CreateInstance(Type.GetTypeFromCLSID(new("56FDF344-FD6D-11D0-958A-006097C9A090"))!)!;
            list.HrInit();
            return list;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { return null; }
    }

    [ComImport, Guid("56FDF342-FD6D-11D0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList { void HrInit(); void AddTab(nint window); void DeleteTab(nint window); }

    /// <summary>A button that says what it would do: known by its words, or else by having changed.</summary>
    static bool IsOn(string text, string first, bool atFirst, Regex on, Regex off) => on.IsMatch(text) || !off.IsMatch(text) && (text != first) != atFirst;

    /// <summary>What is switched on. Its small form shows little of it, so then the last is still true.</summary>
    static void Learn(Window known, CallLayout call)
    {
        if (call.CameraText.Length > 0)
        {
            known.HasCamera = IsOn(call.CameraText, known.CameraText ??= call.CameraText, known.IsVideo, CallWords.Off, CallWords.On);
            known.IsSharing = call.IsSharing;
        }
        if (call.Muted is not null) known.Muted = call.Muted;
        else if (call.MuteText.Length > 0) known.Muted = IsOn(call.MuteText, known.MuteText ??= call.MuteText, false, CallWords.Unmute, CallWords.Mute);
    }

    /// <summary>It may have become small, and a video has to be large enough for the island.</summary>
    void Grow(nint window, Window known, CallLayout call)
    {
        GetWindowRect(window, out var now);
        int width = now.Right - now.Left, height = now.Bottom - now.Top;
        if (call.End is not null && !known.IsHidden || known.Full == default) known.Full = (width, height);
        if (!known.IsHidden || call.Stage != CallStage.Talking) return;
        var (wide, high) = call.IsVideo ? (Math.Max(1280, known.Full.Width), Math.Max(800, known.Full.Height)) : known.Full;
        if (width < wide || height < high) SetWindowPos(window, 0, 0, 0, wide, high, 0x4000 | 0x0016 /* keep place and order, no activate */);
    }

    public void Do(CallAct act)
    {
        if (state is not { } now || !windows.TryGetValue(now.Window, out var known)) return;
        switch (act)
        {
            case CallAct.Show:
                ShowIt(now.Window, known);
                break;
            case CallAct.Hide:
                PutAway(now.Window, known);
                nextLook = 0;
                break;
            case CallAct.Accept:
                if (now.Layout.Accept is { } answer) _ = Finish(now.Elements[answer]);
                break;
            case CallAct.Decline or CallAct.End: End(); break;
            case CallAct.Mute or CallAct.Camera: PressIn(act); break;
            case CallAct.Share:
                if (!now.Layout.IsSharing && app.ShowsToShare)
                {
                    // What to share is asked by WhatsApp or Windows, so its window has to be there until it is decided.
                    known.AsksToShare = true;
                    Do(CallAct.Show);
                }
                PressIn(act);
                known.NextSight = 0; // to be seen soon whether it shares now
                break;
        }

        // WhatsApp takes a press while it is making its window small, and does nothing. So only what is seen afterwards counts.
        async void End()
        {
            if (known.IsEnding) return;
            known.IsEnding = true;
            bool over = false;
            for (int attempt = 0; attempt < 4 && !over; attempt++)
            {
                var button = await Find();
                if (button is null && !(over = await IsOver()))
                {
                    if (GetForegroundWindow() is var front && front != now.Window) known.Before = front;
                    Desktop.GiveFocus(now.Window); // its small form has no such button
                    for (int i = 0; i < 12 && button is null; i++)
                    {
                        await Task.Delay(80);
                        button = await Find();
                    }
                    await Task.Delay(150); // until it has settled
                }
                if (button is not null) await Task.Run(() => Press(button));
                for (int i = 0; i < 12 && !over; i++)
                {
                    await Task.Delay(100);
                    over = await IsOver();
                }
            }
            known.IsEnding = false;
            if (over) known.IsOver = true;
            else Failed();
            if (known.IsHidden && GetForegroundWindow() == now.Window) Desktop.GiveFocus(known.Before);
            nextLook = 0;

            async Task<AutomationElement?> Find()
            {
                var (parts, elements) = await Task.Run(() => PartsOf(now.Window));
                return app.Read(parts) is { } call && (call.End ?? call.Decline) is { } index ? elements[index] : null;
            }

            async Task<bool> IsOver()
            {
                if (!IsWindowVisible(now.Window)) return true;
                var (parts, _) = await Task.Run(() => PartsOf(now.Window));
                return parts.Count > 0 && (app.IsEnd(parts) || app.Read(parts) is null);
            }
        }

        async void PressIn(CallAct which)
        {
            var button = ButtonIn(now.Parts, now.Elements);
            if (button is null)
            {
                // Its small form has few of them. It becomes large when it is the one that is used.
                if (GetForegroundWindow() is var front && front != now.Window) known.Before = front;
                SetForegroundWindow(now.Window);
                for (int i = 0; i < 25 && button is null; i++)
                {
                    await Task.Delay(100);
                    var (parts, elements) = await Task.Run(() => PartsOf(now.Window));
                    button = ButtonIn(parts, elements);
                }
                if (button is null) Failed();
                else
                {
                    var asItWas = app.Read((await Task.Run(() => PartsOf(now.Window))).Parts);
                    if (asItWas is { } first) Learn(known, first);
                    await Finish(button);
                    // What came of it has to be seen before it is small again.
                    for (int i = 0; i < 15; i++)
                    {
                        if (app.Read((await Task.Run(() => PartsOf(now.Window))).Parts) is { End: not null } then && (then.CameraText, then.MuteText, then.IsSharing) != (asItWas?.CameraText, asItWas?.MuteText, asItWas?.IsSharing))
                        {
                            Learn(known, then);
                            break;
                        }
                        await Task.Delay(60);
                    }
                }
                if (known.IsHidden) Desktop.GiveFocus(known.Before); // what is typed must not go to a window nobody sees
            }
            else await Finish(button);

            AutomationElement? ButtonIn(List<CallPart> parts, List<AutomationElement> elements) => app.ButtonFor(which, parts) is { } index ? elements[index] : null;
        }

        async Task Finish(AutomationElement button)
        {
            if (!await Task.Run(() => Press(button))) Failed();
            nextLook = 0;
        }

        // Then it has to be done by hand.
        void Failed() => ShowIt(now.Window, known);
    }

    void ShowIt(nint window, Window known)
    {
        if (GetForegroundWindow() is var front && front != window) known.Before = front;
        known.IsWanted = true;
        Hide(window, known, false);
        SetForegroundWindow(window);
    }

    void PutAway(nint window, Window known)
    {
        (known.IsWanted, known.AsksToShare) = (false, false);
        Hide(window, known, true);
        // What is typed must not go to a window nobody sees. If it was in front from the beginning, the next one behind it gets the focus.
        if (GetForegroundWindow() == window) Desktop.GiveFocus(known.Before != 0 ? known.Before : Desktop.Windows(_ => false).Find(w => w != window && !IsIconic(w)));
    }

    /// <summary>Presses what is at this place of the window, whose live picture was clicked. False when there is nothing to press.</summary>
    /// <param name="really">Or else only asks.</param>
    public bool PressAt(System.Windows.Point at, bool really)
    {
        if (state is not { } now || CallPart.Under(now.Parts, at) is not { } index) return false;
        if (really) Now();
        return true;

        async void Now()
        {
            await Task.Run(() => Press(now.Elements[index])); // what comes of it is seen in the picture
            nextLook = 0;
        }
    }

    static bool Press(AutomationElement button)
    {
        try
        {
            if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
            else if (button.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) ((TogglePattern)toggle).Toggle();
            else if (button.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) ((SelectionItemPattern)select).Select();
            else if (button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var open)) ((ExpandCollapsePattern)open).Expand();
            else return false;
            return true;
        }
        catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or COMException or InvalidOperationException) { return false; }
    }

    /// <summary>Everything is given back.</summary>
    public void Stop()
    {
        foreach (var (window, known) in windows) Hide(window, known, false);
        windows.Clear();
        Unhook();
        (process, state, answered, nextProcess) = (0, null, 0, 0);
    }

    // ---- Notes for finding out how a call window is built, only when they are switched on

    internal static string NotesFile { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "calls.txt");
    const int LongestNotes = 300_000;

    /// <summary>Only names of parts in the program, and what is written on buttons. Never who is calling.</summary>
    void Note(Window known, List<CallPart> parts)
    {
        if (!Settings.Current.CallNotes || parts.Count == 0) return;
        var text = string.Join("\r\n", parts.Select(p => $"  {p.Type} {p.Id}{(p.Type is "Button" or "CheckBox" ? $" \"{p.Text}\" [{string.Join(' ', p.Inside)}]" : p.Text.Length > 0 ? $" ({p.Text.Length} letters)" : "")}{(p.Offscreen ? " unseen" : "")}{(p.Checked is { } on ? on ? " on" : " off" : "")}"));
        if (text == known.Notes) return;
        known.Notes = text;
        try
        {
            AppendNotes($"{DateTime.Now:HH:mm:ss.f} {(app.Read(parts) is { } l ? $"{l.Stage}, accept {l.Accept}, decline {l.Decline}, end {l.End}, mute {l.Mute}" : "not understood")}\r\n{text}\r\n\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A full file is moved to calls.old.txt and a new one begun, so that the newest notes are always kept.</summary>
    internal static void AppendNotes(string entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(NotesFile)!);
        if (File.Exists(NotesFile) && new FileInfo(NotesFile).Length >= LongestNotes) File.Move(NotesFile, Path.ChangeExtension(NotesFile, ".old.txt"), overwrite: true);
        File.AppendAllText(NotesFile, entry);
    }

    /// <summary>What WhatsApp Web's page has of a call, told by the extension: names of icons and kinds of parts only.</summary>
    internal static void NoteWeb(string text)
    {
        if (!Settings.Current.CallNotes) return;
        try
        {
            AppendNotes($"{DateTime.Now:HH:mm:ss.f} {text.ReplaceLineEndings("\r\n")}\r\n\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static string TitleOf(nint window)
    {
        var title = new StringBuilder(128);
        GetWindowTextW(window, title, title.Capacity);
        return title.ToString();
    }

    static string ClassOf(nint window)
    {
        var name = new StringBuilder(64);
        GetClassNameW(window, name, name.Capacity);
        return name.ToString();
    }

    delegate void WinEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint from, uint to, nint module, WinEvent call, int process, int thread, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern bool PostMessageW(nint window, uint message, nint first, nint second);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern bool PrintWindow(nint window, nint context, uint flags);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Desktop.RECT at);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder title, int length);
    delegate bool EachWindow(nint window, nint data);
    [DllImport("user32")] static extern bool EnumWindows(EachWindow each, nint data);
}
