using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using Windows.Data.Xml.Dom;

namespace Dyna.App;

enum CallStage { Ringing, Talking }

enum CallAct { Accept, Decline, Mute, Show, End }

/// <param name="Muted">Null when the app doesn't say.</param>
/// <param name="Since">When it was answered, in the time of <see cref="Environment.TickCount64"/>. Null when that isn't known, such as for a call made from here.</param>
/// <param name="HasWindow">There is a window that can be shown.</param>
sealed record Call(string App, string Name, bool IsVideo, CallStage Stage, bool CanMute, bool? Muted, long? Since, bool HasWindow)
{
    public System.Windows.Media.Imaging.BitmapSource? Photo { get; init; }
}

/// <summary>What the parts of a call window are. They are told by their names in the program, which are the same in every language.</summary>
/// <param name="Offscreen">There, but not seen at the moment.</param>
/// <param name="Inside">The names of the parts inside, for a button.</param>
readonly record struct CallPart(string Id, string Type, string Text, bool Offscreen, bool? Checked, string[] Inside);

/// <summary>How to read the call window of WhatsApp. The numbers are those of the parts.</summary>
readonly record struct CallLayout(string Name, CallStage Stage, bool IsVideo, int? Accept, int? Decline, int? End, int? Mute, bool? Muted)
{
    static readonly string[] signs = ["ConvoName", "CallType", "NewEndCallButton", "IncomingCallText", "PeerName", "CalleeName", "ParticipantNameLabel", "CompactMuteButton"];
    public static IReadOnlyList<string> Signs => signs;
    static readonly string[] names = ["ConvoName", "PeerName", "CalleeName", "ParticipantNameLabel", "ParticipantNameLabelFadeOut"];
    /// <summary>Buttons in the window that have nothing to do with answering.</summary>
    static readonly Regex others = new("^(New|Mic|Video|Voice|Compact|Warning|Bug|Coex|Screen|Close|Minimize|Maximize|Restore|Lobby|Settings|Stop|Cancel|Chevron)", RegexOptions.IgnoreCase);

    /// <summary>Null when it isn't a call, or when it can't be told how to answer it or end it.</summary>
    public static CallLayout? Read(IReadOnlyList<CallPart> parts)
    {
        if (!parts.Any(p => signs.Contains(p.Id))) return null;
        int? Find(params string[] ids) => parts.Index().Where(p => ids.Contains(p.Item.Id) && !p.Item.Offscreen).Select(p => (int?)p.Index).FirstOrDefault();
        var name = names.SelectMany(n => parts.Where(p => p.Id == n && p.Text.Length > 0)).Select(p => p.Text).FirstOrDefault() ?? "";
        // While it rings, a voice call has a button that only those have.
        bool video = parts.Any(p => p.Id == "CallType") ? !parts.Any(p => p.Id == "VoiceOnlyMicMuteBUtton" && !p.Offscreen) : parts.Any(p => p.Id is "VideoGrid" or "MainStreamView" or "CalleeName" or "PipStreamView" && !p.Offscreen);
        if (Find("NewEndCallButton") is { } end)
        {
            var mute = Find("NewMicMuteButton", "MicMuteButton", "CompactMuteButton");
            return new(name, CallStage.Talking, video, null, null, end, mute, mute is { } m ? parts[m].Checked : null);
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
}

static class CallWords
{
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
/// WhatsApp has no way for other programs to answer its calls, so its call window is hidden and its buttons are pressed there.
/// It is hidden only while there are buttons that Dyna has found. Whatever isn't understood stays, or comes back, as WhatsApp made it.
/// </summary>
sealed class CallWindows
{
    const string WindowClass = "WinUIDesktopWin32WindowClass", App = "WhatsApp";
    const int Away = -20_000, Look = 250, PhotoTime = 4000, Undecided = 1500, Settled = 500, Between = 1500, Connecting = 4000 /* there are no buttons for a moment after answering */;

    sealed class Window(nint window, long since)
    {
        public readonly long Since = since;
        public bool IsHidden = Desktop.IsBoxHidden(window); // left so by a Dyna that was killed
        public long? CallAt; // when it was last understood as a call
        public bool IsOther, IsWanted /* shown by the user */;
        public (int X, int Y)? Place; // where WhatsApp had put it
        public string Notes = "";
    }

    readonly Dictionary<nint, Window> windows = [];
    readonly WinEvent onShow;
    readonly Func<string, bool> isCalling;
    nint[] hooks = [];
    int process;
    long nextProcess, nextLook, answered;
    volatile bool looking;
    volatile State? state;
    (string Name, System.Windows.Media.Imaging.BitmapSource? Picture, int Sum) photo; // kept when another window comes for the same call
    readonly ITaskbarList? taskbar = Taskbar();

    sealed record State(nint Window, CallLayout Layout, List<AutomationElement> Elements);

    /// <param name="isCalling">Whether a program is one whose calls are taken over. Another one in tests.</param>
    public CallWindows(Func<string, bool>? isCalling = null)
    {
        this.isCalling = isCalling ?? (p => p.Contains(@"\5319275A.WhatsAppDesktop_", StringComparison.OrdinalIgnoreCase));
        onShow = (_, _, window, what, child, _, _) => { if (what == 0 && child == 0) Came(window); };
    }

    public Call? Current => state is not { } s ? null
        : new(App, s.Layout.Name, s.Layout.IsVideo, s.Layout.Stage, s.Layout.Mute is not null, s.Layout.Muted, s.Layout.Stage == CallStage.Talking && answered > 0 ? answered : null, true) { Photo = photo.Name == s.Layout.Name ? photo.Picture : null };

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
        foreach (var p in Process.GetProcessesByName("WhatsApp.Root"))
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
        if (ClassOf(window) != WindowClass) return;
        long now = Environment.TickCount64;
        if (!windows.TryGetValue(window, out var known)) windows[window] = known = new(window, now);
        if (known.IsOther || known.IsWanted) return;
        Hide(window, known, true);
        nextLook = 0;
    }

    /// <summary>Off the screen too, because Windows' animation for a new window shows it even when it is see-through.</summary>
    void Hide(nint window, Window known, bool hide)
    {
        GetWindowRect(window, out var now);
        bool isAway = now.Left <= Away / 2;
        if (known.IsHidden == hide && isAway == hide) return;
        known.IsHidden = hide;
        if (hide)
        {
            Desktop.HideBox(window, true);
            Unlist(true);
            if (isAway) return;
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
                var (parts, elements) = await Task.Run(() => PartsOf(window));
                if (!windows.ContainsKey(window)) continue; // closed or switched off meanwhile
                Note(known, parts);
                var layout = CallLayout.Read(parts);
                long age = Environment.TickCount64 - known.Since;
                if (layout is { } call)
                {
                    known.CallAt = Environment.TickCount64;
                    // It may load a moment after the window has come.
                    if (call.Stage == CallStage.Ringing && age < PhotoTime || photo.Name != call.Name)
                    {
                        int picture = parts.FindIndex(p => p.Id == "AvatarPicture");
                        var (seen, sum) = picture < 0 ? default : await Task.Run(() => PhotoIn(window, elements[picture]));
                        if (photo.Name != call.Name || seen is not null && sum != photo.Sum) photo = (call.Name, seen, sum);
                    }
                    found ??= new(window, call, elements);
                    // A film has to be seen, so the window comes when a video call has been answered.
                    Hide(window, known, !known.IsWanted && !(call.IsVideo && call.Stage == CallStage.Talking));
                }
                else if (known.CallAt is { } before && Environment.TickCount64 - before < Connecting)
                {
                    if (Environment.TickCount64 - before < Between && state?.Window == window) found ??= state;
                }
                else if (known.CallAt is null && parts.Count > 3 && age > Settled && !parts.Any(p => CallLayout.Signs.Contains(p.Id)))
                {
                    known.IsOther = true;
                    Hide(window, known, false);
                }
                else if (age > Undecided) Hide(window, known, false);
            }
            if (found is null) answered = 0;
            else if (found.Layout.Stage == CallStage.Talking && state?.Layout.Stage == CallStage.Ringing) answered = Environment.TickCount64;
            state = found;
        }
        finally { looking = false; }
    }

    List<nint> Open()
    {
        var open = new List<nint>();
        for (nint window = 0; (window = FindWindowExW(0, window, WindowClass, null)) != 0;)
        {
            GetWindowThreadProcessId(window, out int id);
            if (id == process && IsWindowVisible(window)) open.Add(window);
        }
        return open;
    }

    static (List<CallPart> Parts, List<AutomationElement> Elements) PartsOf(nint window)
    {
        var parts = new List<CallPart>();
        var elements = new List<AutomationElement>();
        try
        {
            var request = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
            foreach (var property in new[] { AutomationElement.AutomationIdProperty, AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.IsOffscreenProperty, TogglePattern.ToggleStateProperty }) request.Add(property);
            using (request.Activate())
                foreach (AutomationElement one in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var type = one.Cached.ControlType.ProgrammaticName["ControlType.".Length..];
                    string[] inside = type == "Button" ? [.. one.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(i => i.Cached.AutomationId).Where(i => i.Length > 0)] : [];
                    parts.Add(new(one.Cached.AutomationId, type, one.Cached.Name, one.Cached.IsOffscreen, one.GetCachedPropertyValue(TogglePattern.ToggleStateProperty, true) is ToggleState s ? s == ToggleState.On : null, inside));
                    elements.Add(one);
                    if (parts.Count > 400) break; // no call window is that large
                }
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

    public void Do(CallAct act)
    {
        if (state is not { } now || !windows.TryGetValue(now.Window, out var known)) return;
        if (act == CallAct.Show)
        {
            known.IsWanted = !known.IsWanted;
            Hide(now.Window, known, !known.IsWanted);
            if (known.IsWanted) SetForegroundWindow(now.Window);
            return;
        }
        var number = act switch { CallAct.Accept => now.Layout.Accept, CallAct.Decline => now.Layout.Decline, CallAct.Mute => now.Layout.Mute, _ => now.Layout.End };
        if (number is not { } index || index >= now.Elements.Count) return;
        var button = now.Elements[index];
        Task.Run(() => Press(button)).ContinueWith(t =>
        {
            nextLook = 0;
            if (t.Result) return;
            // Then it has to be done by hand.
            known.IsWanted = true;
            Hide(now.Window, known, false);
            SetForegroundWindow(now.Window);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    static bool Press(AutomationElement button)
    {
        try
        {
            if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
            else if (button.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) ((TogglePattern)toggle).Toggle();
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
    static void Note(Window known, List<CallPart> parts)
    {
        if (!Settings.Current.CallNotes || parts.Count == 0) return;
        var text = string.Join("\r\n", parts.Select(p => $"  {p.Type} {p.Id}{(p.Type is "Button" or "CheckBox" ? $" \"{p.Text}\" [{string.Join(' ', p.Inside)}]" : p.Text.Length > 0 ? $" ({p.Text.Length} letters)" : "")}{(p.Offscreen ? " unseen" : "")}{(p.Checked is { } on ? on ? " on" : " off" : "")}"));
        if (text == known.Notes) return;
        known.Notes = text;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(NotesFile)!);
            if (!File.Exists(NotesFile) || new FileInfo(NotesFile).Length < LongestNotes) File.AppendAllText(NotesFile, $"{DateTime.Now:HH:mm:ss.f} {(CallLayout.Read(parts) is { } l ? $"{l.Stage}, accept {l.Accept}, decline {l.Decline}, end {l.End}, mute {l.Mute}" : "not understood")}\r\n{text}\r\n\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern bool PrintWindow(nint window, nint context, uint flags);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Desktop.RECT at);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string type, string? title);
}
