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
    public string? Code { get; } = OneTimeCode.In($"{Title}\n{Body}");
    /// <summary>Usually the title is the sender, but some put the message itself there, and Truecaller names the sender after "OTP •".</summary>
    public string Sender => OneTimeCode.SenderIn(Body) is { } named ? named : Title.Length == 0 || OneTimeCode.Mentioned(Title) ? App : Title;
}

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
    HashSet<uint>? known; // null while there is no access
    nint box;
    bool revealed;
    int reading;
    readonly Repeats repeats = new();
    long? shownSince;
    int arrivals; // since the box came up
    long nextLook, nextRead;
    volatile IReadOnlyList<(string Title, string[] Buttons)> inBox = [];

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
            known = [.. (await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast)).Select(n => n.Id)];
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
            (shownSince, revealed, arrivals, inBox) = (null, false, 0, []);
            return;
        }
        // Windows shows them one after the other, up to 25 s each. A box that stays longer waits for an answer, and its buttons can't be pressed from here.
        if (now - (shownSince ??= now) >= 35000L * Math.Max(1, arrivals)) Reveal();
        if (now < nextRead) return;
        nextRead = now + 200; // another may join the first
        if (Interlocked.Exchange(ref reading, 1) == 0) _ = Task.Run(Read);
    }

    /// <summary>Only for as long as Windows has its box open: the buttons are pressed there.</summary>
    public IReadOnlyList<string> ButtonsOf(Notice notice) => inBox.FirstOrDefault(b => b.Title == notice.Title).Buttons ?? [];

    /// <summary>Presses a button of the notification in Windows' own box, which is there although nobody sees it.</summary>
    public void Press(Notice notice, int number)
    {
        var window = box;
        Task.Run(() => Ask<object>(() =>
        {
            if (ButtonsIn(window).FirstOrDefault(b => b.Title == notice.Title).Buttons is { } buttons && number < buttons.Count)
                ((InvokePattern)buttons[number].GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            return null;
        }));
    }

    /// <summary>Without those that send a typed text, which Windows calls BuddyButton.</summary>
    static List<(string Title, List<AutomationElement> Buttons)> ButtonsIn(nint window)
    {
        static PropertyCondition Id(string id) => new(AutomationElement.AutomationIdProperty, id);
        var found = new List<(string, List<AutomationElement>)>();
        foreach (AutomationElement one in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)))
            if (one.FindFirst(TreeScope.Descendants, Id("Title")) is { } title)
                found.Add((title.Current.Name.Trim(), [.. one.FindAll(TreeScope.Descendants, Id("VerbButton")).Cast<AutomationElement>()]));
        return found;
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
            inBox = Ask(() => ButtonsIn(box).ConvertAll(b => (b.Title, b.Buttons.ConvertAll(x => x.Current.Name).ToArray()))) ?? [];
            var all = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            if (known is not { } before) return;
            known = [.. all.Select(n => n.Id)];
            // Older ones came in silently, so they are not news.
            foreach (var n in all.Where(n => !before.Contains(n.Id) && DateTimeOffset.Now - n.CreationTime < TimeSpan.FromSeconds(10)).OrderBy(n => n.CreationTime))
            {
                arrivals++;
                var (id, app, icon) = await ReadApp(n);
                var texts = n.Notification.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0).ToList() ?? [];
                if (id.Contains("WindowsAlarms") || id.Contains("Calling") || OneTimeCode.Call().IsMatch(string.Join("\n", texts))) Reveal(); // ringing can't wait
                if (!repeats.IsRepeat($"{id}\n{string.Join("\n", texts)}", Environment.TickCount64)) arrived(new(app, icon, n.CreationTime, texts.FirstOrDefault() ?? app, string.Join("\n", texts.Skip(1))) { Id = n.Id });
            }
        }
        catch (UnauthorizedAccessException) { Stop(); } // access was taken away in Windows' settings
        catch (COMException) { } // tried again while the box is up
        finally { reading = 0; }
    }

    static async Task<(string Id, string Name, BitmapSource? Icon)> ReadApp(UserNotification n)
    {
        string id = "", name = "Notification";
        try
        {
            if (n.AppInfo is not { } app) return (id, name, null);
            id = app.AppUserModelId;
            name = app.DisplayInfo.DisplayName;
            return (id, name, await Player.ReadCover(app.DisplayInfo.GetLogo(new(32, 32))) ?? Desktop.IconOf(id)); // desktop apps give no logo
        }
        catch (Exception e) when (e is COMException or FileNotFoundException or ArgumentException or InvalidOperationException) { return (id, name, null); } // not every app has these
    }
}
