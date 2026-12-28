using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Dyna.App;

/// <summary>A notification of another app. The code is set when it brings a one-time password.</summary>
sealed record Notice(string App, BitmapSource? Icon, DateTimeOffset At, string Title, string Body)
{
    /// <summary>Windows' number for it.</summary>
    public uint Id { get; init; }
    /// <summary>Windows' name for the app.</summary>
    public string AppId { get; init; } = "";
    public string? Code { get; } = OneTimeCode.In($"{Title}\n{Body}");
    /// <summary>Usually the title is the sender, but some put the message itself there, and Truecaller names the sender after "OTP •".</summary>
    public string Sender => OneTimeCode.SenderIn(Body) is { } named ? named : Title.Length == 0 || OneTimeCode.Mentioned(Title) ? App : Title;
}

/// <summary>A call that comes in, told by a notification, with the numbers of its buttons.</summary>
sealed record Ring(Notice Notice, int Accept, int Decline);

static partial class OneTimeCode
{
    [GeneratedRegex(@"\b(otp|one[- ]?time\s+(password|passcode|pin|code)|(verification|verify|security|log-?in|sign-?in|confirmation|authentication|access)\s+(code|pin)|passcode|2fa|code\s+is|your\s+([\w-]+\s+)?code|is\s+your\b.{0,30}\bcode)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Talk();

    [GeneratedRegex(@"\b(promo|coupon|discount|voucher)", RegexOptions.IgnoreCase)]
    private static partial Regex Offer();

    // Not a part of a longer number, date, time or phone number, nor an amount, nor the end of a card or account number.
    [GeneratedRegex(@"(?<!\d|\d[-/.:, ]|[*x₹$€£+])(?<!\b(rs|inr|usd|eur|ending|ending\s+(in|with)|card|a/c|acct|account)\.?\s*(no\.?\s*)?)(\d{3}[- ]\d{3}|\d{4,8})(?!\d|[-/.:, ]\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    [GeneratedRegex(@"^OTP\s*[•·]\s*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Named();

    public static string? SenderIn(string text) => Named().Match(text) is { Success: true } found ? found.Groups[1].Value.Trim() : null;

    /// <summary>It rings, and has to be answered in Windows' own box.</summary>
    [GeneratedRegex(@"\bincoming\b.{0,20}\bcall\b", RegexOptions.IgnoreCase)]
    public static partial Regex Call();

    public static bool Mentioned(string text) => Talk().IsMatch(text) && !Offer().IsMatch(text);

    public static string? In(string text) =>
        Mentioned(text) && Number().Match(text) is { Success: true } found ? found.Value.Replace("-", "").Replace(" ", "") : null;
}

/// <summary>
/// Takes over the notifications that Windows would show in a box at the corner of the screen, and hides that box.
/// They are read only when Windows shows the box, so its own rules stay in force: do not disturb, and apps that are turned off.
/// </summary>
sealed class Inbox(Action<Notice> arrived)
{
    /// <summary>The name of an app that sends notifications. Raised on any thread.</summary>
    public event Action<string>? Seen;

    /// <summary>A call that is coming in. Windows' box for it stays hidden, as Dyna has its buttons.</summary>
    public Ring? Ringing => ringing;
    volatile Ring? ringing;

    HashSet<uint>? known; // null while there is no access
    nint box;
    bool revealed;
    int reading;
    readonly Repeats repeats = new();
    long? shownSince;
    int arrivals; // since the box came up
    long nextLook, nextRead;
    volatile IReadOnlyList<(string Text, string[] Buttons)> inBox = [];
    /// <summary>Read already, but Windows has not shown its box yet: it shows one after the other. With the time they came.</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> pending = new();
    /// <summary>Since when the box shows them.</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> shownAt = new();
    long closedSince;
    string? lastBare;

    /// <summary>Off, Windows shows its own box again.</summary>
    public void TurnOn(bool on)
    {
        if (on && known is null) Start();
        else if (!on && known is not null) Stop();
    }

    async void Start()
    {
        try
        {
            if (await UserNotificationListener.Current.RequestAccessAsync() != UserNotificationListenerAccessStatus.Allowed) return;
            var before = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            known = [.. before.Select(n => n.Id)];
            foreach (var app in before.Select(NameOf).OfType<string>().Distinct()) Seen?.Invoke(app);
        }
        catch (COMException) { } // Windows keeps showing them
    }

    public void Tick(long now)
    {
        if (known is null) return;
        if (now >= nextLook)
        {
            // Windows makes a new one when its shell restarts.
            nextLook = now + 1000;
            box = Desktop.FindNotificationBox();
            if (!revealed) Desktop.HideBox(box, true);
        }
        if (!Desktop.IsBoxShown(box))
        {
            if (shownSince is not null) closedSince = now;
            (shownSince, revealed, arrivals, inBox, ringing) = (null, false, 0, [], null);
            if (now - closedSince > 2000) pending.Clear(); // the next one follows sooner
            return;
        }
        // Windows shows them one after the other, up to 25 s each. A box that stays longer waits for an answer, and its buttons can't be pressed from here.
        if (now - (shownSince ??= now) >= 35000L * Math.Max(1, arrivals) && ringing is null) Reveal();
        if (now < nextRead) return;
        nextRead = now + 200; // another may join the first
        if (Interlocked.Exchange(ref reading, 1) == 0) _ = Task.Run(Read);
    }

    /// <summary>Only for as long as Windows has its box open: the buttons are pressed there.</summary>
    public IReadOnlyList<string> ButtonsOf(Notice notice) => inBox.FirstOrDefault(b => b.Text.Contains(notice.Title)).Buttons ?? [];

    /// <summary>Its buttons, if it has any, are still to come.</summary>
    public bool IsPending(Notice notice) => pending.TryGetValue(notice.Title, out var since) && Environment.TickCount64 - since < 20_000;

    /// <summary>Presses a button of the notification in Windows' own box, which is there although nobody sees it.</summary>
    public void Press(Notice notice, int number)
    {
        var window = box;
        Task.Run(() => Ask<object>(() =>
        {
            WaitFor(notice);
            if (InBox(window).FirstOrDefault(b => b.Text.Contains(notice.Title)).Buttons is { } buttons && number < buttons.Count)
                Invoke(buttons[number]);
            return null;
        }));
    }

    /// <summary>Until the box is gone: an answer must not get lost. If it can't be given here, Windows shows its box.</summary>
    public void Answer(Ring ring, bool accept)
    {
        var window = box;
        Task.Run(() =>
        {
            AllowSetForegroundWindow(-1);
            WaitFor(ring.Notice);
            for (int i = 0; i < 3; i++)
            {
                if (Find() is not { } buttons) { ringing = null; return; }
                Ask<object>(() => { if ((accept ? ring.Accept : ring.Decline) is var number && number < buttons.Count) Invoke(buttons[number]); return null; });
                for (int wait = 0; wait < 20; wait++)
                {
                    if (Find() is null) { ringing = null; return; }
                    Thread.Sleep(50);
                }
            }
            ringing = null;
            Reveal();
        });

        List<AutomationElement>? Find() => !Desktop.IsBoxShown(window) ? null : Ask(() => InBox(window).FirstOrDefault(b => b.Text.Contains(ring.Notice.Title)).Buttons);
    }

    /// <summary>Windows ignores clicks while the box is still moving in.</summary>
    void WaitFor(Notice notice)
    {
        // One that has just come may not have been seen in the box yet.
        for (int i = 0; i < 30 && DateTimeOffset.Now - notice.At < TimeSpan.FromSeconds(3) && !shownAt.Keys.Any(s => s.Contains(notice.Title)); i++) Thread.Sleep(50);
        if (shownAt.FirstOrDefault(s => s.Key.Contains(notice.Title)) is { Key: not null, Value: var since })
            Thread.Sleep((int)Math.Clamp(since + 800 - Environment.TickCount64, 0, 800));
    }

    /// <summary>The same as a click on Windows' own box: that one is clicked while it is there, and later Windows' list tells what it would have opened.</summary>
    public void Open(Notice notice, bool orApp = true)
    {
        var window = box;
        Task.Run(() =>
        {
            AllowSetForegroundWindow(-1); // for the app, which Windows opens
            WaitFor(notice);
            bool clicked = false;
            for (int i = 0; i < 3 && !clicked && Find() is { } whole; i++)
            {
                Ask<object>(() => { Invoke(whole); return null; });
                // It goes when Windows has taken the click. While it is still moving, Windows says nothing and does nothing.
                for (int wait = 0; wait < 20 && !(clicked = Find() is null); wait++) Thread.Sleep(50);
            }
            if (!clicked && NoticeOpen.Open(notice.AppId, notice.Id, orApp)) Dismiss(notice);
        });

        AutomationElement? Find() => !Desktop.IsBoxShown(window) ? null : Ask(() =>
        {
            var boxes = InBox(window).Where(b => b.Text.Contains(notice.Title)).ToList();
            // One chat may have sent several.
            return boxes.FirstOrDefault(b => b.Text.Contains(notice.Body.Split('\n')[0])).Whole ?? boxes.FirstOrDefault().Whole;
        });
    }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);

    static void Invoke(AutomationElement button) => ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();

    /// <summary>What the box shows: all its text, the buttons without those that send a typed text (Windows calls them BuddyButton), and the one that puts it away.</summary>
    static List<(string Text, List<AutomationElement> Buttons, AutomationElement? Away, AutomationElement Whole)> InBox(nint window)
    {
        static PropertyCondition Id(string id) => new(AutomationElement.AutomationIdProperty, id);
        var found = new List<(string, List<AutomationElement>, AutomationElement?, AutomationElement)>();
        foreach (AutomationElement one in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)))
            found.Add((one.Current.Name, [.. one.FindAll(TreeScope.Descendants, Id("VerbButton")).Cast<AutomationElement>()], one.FindFirst(TreeScope.Descendants, Id("DismissButton")), one));
        return found;
    }

    /// <summary>
    /// When others wait behind one without buttons, it goes to Windows' notification center at once. Otherwise the next box, and
    /// with it the buttons of the next notification, would come only after about 6 seconds.
    /// </summary>
    void MakeWay(List<(string Text, List<AutomationElement> Buttons, AutomationElement? Away, AutomationElement Whole)> boxes)
    {
        foreach (var shown in pending.Keys.Where(p => boxes.Any(b => b.Text.Contains(p)))) pending.TryRemove(shown, out _);
        var bare = boxes is [{ Buttons.Count: 0, Away: not null }] ? boxes[0].Text : null;
        // Twice, because the buttons of a box that has just opened may come a moment later.
        if (bare is not null && bare == lastBare && !pending.IsEmpty && !revealed) Ask<object>(() => { Invoke(boxes[0].Away!); return null; });
        lastBare = bare;
    }

    /// <summary>The box may close at any moment.</summary>
    static T? Ask<T>(Func<T?> ask) where T : class
    {
        try { return ask(); }
        catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or COMException or InvalidOperationException or ArgumentException) { return null; }
    }

    /// <summary>Gives the box back, until it closes by itself.</summary>
    void Reveal()
    {
        revealed = true;
        Desktop.HideBox(box, false);
    }

    /// <summary>When Dyna ends, notifications must not be lost.</summary>
    public void Stop()
    {
        known = null;
        Desktop.HideBox(box, false);
    }

    /// <summary>Removes it from Windows' list as well.</summary>
    public static void Dismiss(Notice notice)
    {
        try { UserNotificationListener.Current.RemoveNotification(notice.Id); }
        catch (Exception e) when (e is COMException or ArgumentException or UnauthorizedAccessException) { } // it is gone already
    }

    async Task Read()
    {
        try
        {
            var boxes = Ask(() => InBox(box)) ?? [];
            foreach (var gone in shownAt.Keys.Where(k => !boxes.Any(b => b.Text == k))) shownAt.TryRemove(gone, out _);
            foreach (var b in boxes) shownAt.TryAdd(b.Text, Environment.TickCount64);
            inBox = Ask(() => boxes.ConvertAll(b => (b.Text, b.Buttons.ConvertAll(x => x.Current.Name).ToArray()))) ?? [];
            var all = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            if (known is not { } before) return;
            if (ringing is { } over && !all.Any(n => n.Id == over.Notice.Id)) ringing = null;
            known = [.. all.Select(n => n.Id)];
            // Older ones came in silently, so they are not news.
            foreach (var n in all.Where(n => !before.Contains(n.Id) && DateTimeOffset.Now - n.CreationTime < TimeSpan.FromSeconds(10)).OrderBy(n => n.CreationTime))
            {
                try
                {
                    arrivals++;
                    var (id, app, icon) = await ReadApp(n);
                    var texts = n.Notification.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0).ToList() ?? [];
                    if (Settings.Current.Calls && NoticeOpen.Describe(n.Id) is { } description && CallWords.InNotification(description) is { } answers)
                    {
                        ringing = new(new(app, icon, n.CreationTime, texts.FirstOrDefault() ?? app, string.Join("\n", texts.Skip(1))) { Id = n.Id, AppId = id }, answers.Accept, answers.Decline);
                        continue;
                    }
                    // A call Phone Link copies from the phone can't be answered there, and the phone and the app on the PC ring by themselves.
                    if (IsCopiedCall(id, texts)) continue;
                    // A browser's is of a web page, such as WhatsApp Web's, whose call is in the island by the extension, or else its buttons are in the notification island.
                    if (id.Contains("WindowsAlarms") || id.Contains("Calling") || OneTimeCode.Call().IsMatch(string.Join("\n", texts)) && !IsBrowser(app)) Reveal(); // ringing can't wait
                    if (!repeats.IsRepeat($"{id}\n{string.Join("\n", texts)}", Environment.TickCount64)) Arrive(new(app, icon, n.CreationTime, texts.FirstOrDefault() ?? app, string.Join("\n", texts.Skip(1))) { Id = n.Id, AppId = id });
                }
                catch (COMException) { known?.Remove(n.Id); } // read again the next time, or it would be lost
            }
            MakeWay(boxes);

            void Arrive(Notice notice)
            {
                pending[notice.Title] = Environment.TickCount64;
                arrived(notice);
                if (notice.App.Length > 0) Seen?.Invoke(notice.App);
            }
        }
        catch (UnauthorizedAccessException) { Stop(); } // access was taken away in Windows' settings
        catch (COMException) { } // tried again while the box is up
        finally { reading = 0; }
    }

    internal static bool IsBrowser(string app) => System.Text.RegularExpressions.Regex.IsMatch(app, "chrome|edge|brave|firefox|opera|vivaldi|zen", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static bool IsCopiedCall(string app, IEnumerable<string> texts) => app.Contains("!YourPhoneNotifications_") && OneTimeCode.Call().IsMatch(string.Join("\n", texts));

    /// <summary>Windows' list, newest first: what the bell shows. Also while Windows shows no boxes.</summary>
    public static async Task<List<Notice>> Recent(int most = 30)
    {
        var found = new List<Notice>();
        try
        {
            if (UserNotificationListener.Current.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) return found;
            foreach (var n in (await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast)).OrderByDescending(n => n.CreationTime).Take(most))
            {
                var (id, app, icon) = await ReadApp(n);
                var texts = n.Notification.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0).ToList() ?? [];
                found.Add(new(app, icon, n.CreationTime, texts.FirstOrDefault() ?? app, string.Join("\n", texts.Skip(1))) { Id = n.Id, AppId = id });
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException) { } // what was read so far
        return found;
    }

    static string? NameOf(UserNotification n)
    {
        try { return n.AppInfo?.DisplayInfo.DisplayName is { Length: > 0 } name ? name : null; }
        catch (Exception e) when (e is COMException or FileNotFoundException or ArgumentException or InvalidOperationException) { return null; }
    }

    static async Task<(string Id, string Name, BitmapSource? Icon)> ReadApp(UserNotification n)
    {
        string id = "", name = "Notification";
        try
        {
            if (n.AppInfo is not { } app) return (id, name, null);
            id = app.AppUserModelId;
            name = app.DisplayInfo.DisplayName;
            return (id, name, Desktop.Trim(await Player.ReadCover(app.DisplayInfo.GetLogo(new(64, 64))) ?? Desktop.IconOf(id))); // desktop apps give no logo
        }
        catch (Exception e) when (e is COMException or FileNotFoundException or ArgumentException or InvalidOperationException) { return (id, name, null); } // not every app has these
    }
}
