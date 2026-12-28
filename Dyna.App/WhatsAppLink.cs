using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Dyna.App;

/// <summary>What a click on a message of WhatsApp Web opens: its tab in the browser, or the page the settings name, in the browser they name.</summary>
static class WhatsAppLink
{
    public const string Page = "https://web.whatsapp.com/";
    /// <summary>In <see cref="Settings.WhatsAppBrowser"/>: the window of WhatsApp Web that Dyna keeps running. Empty is automatic, anything else a browser's program.</summary>
    public const string Own = "dyna";

    /// <summary>A browser with the extension that has WhatsApp Web open.</summary>
    /// <param name="CanShow">Since 1.11 it brings the tab to the front.</param>
    internal readonly record struct Tab(string Browser, string? Program, bool CanShow);

    /// <summary>One of the three: a tab, Dyna's own window, or the page in a browser (null is Windows' default one).</summary>
    internal readonly record struct Target(string? Tab, bool IsOwn, string? Program);

    /// <param name="from">The browser that told of the message, or null when it was Dyna's own WhatsApp.</param>
    internal static Target Decide(string chosen, string page, bool isOwn, string? from, string? usual, IEnumerable<Tab> open)
    {
        if (chosen == Own && isOwn) return new(null, true, null);
        var wanted = chosen.Length > 0 && chosen != Own ? chosen : from;
        bool Is(Tab tab, string? program) => program is not null && string.Equals(tab.Program, program, StringComparison.OrdinalIgnoreCase);
        // Another page was asked for, so that one is opened and not the tab.
        if (Uri.TryCreate(page, UriKind.Absolute, out var address) && address.Host == "web.whatsapp.com"
            && open.Where(t => t.CanShow && (wanted is null || Is(t, wanted))).OrderByDescending(t => Is(t, usual)).Select(t => t.Browser).FirstOrDefault() is { } tab) return new(tab, false, null);
        return new(null, false, wanted);
    }

    /// <summary>As typed: "web.whatsapp.com" is enough. Null for what isn't a web page.</summary>
    internal static string? Clean(string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0) return Page;
        if (!typed.Contains("://")) typed = "https://" + typed;
        return Uri.TryCreate(typed, UriKind.Absolute, out var address) && address.Scheme is "https" or "http" && address.Host.Contains('.') && typed.Length < 2000 ? address.AbsoluteUri : null;
    }

    /// <summary>A browser tells of it with the address of the page.</summary>
    public static bool IsFromWeb(Notice notice) => Inbox.IsBrowser(notice.App) && ($"{notice.Title}\n{notice.Body}".Contains("web.whatsapp.com") || NoticeOpen.Describe(notice.Id)?.Contains("web.whatsapp.com") == true);

    /// <summary>The program of the browser a notification is from.</summary>
    internal static string? ProgramOf(Notice notice, IEnumerable<InstalledBrowser> browsers) =>
        browsers.FirstOrDefault(b => Path.GetFileNameWithoutExtension(b.Exe) is var name && (notice.AppId.Contains(name, StringComparison.OrdinalIgnoreCase) || notice.App.Contains(b.Name, StringComparison.OrdinalIgnoreCase)))?.Exe;

    /// <summary>Takes a moment, so not on the window's thread.</summary>
    /// <param name="notice">Null for one of Dyna's own WhatsApp.</param>
    public static void Open(Notice? notice, Action showOwn)
    {
        var s = Settings.Current;
        var browsers = Browsers.Find();
        var chosen = s.WhatsAppBrowser == Own || browsers.Any(b => b.Exe.Equals(s.WhatsAppBrowser, StringComparison.OrdinalIgnoreCase)) ? s.WhatsAppBrowser : ""; // it may have been removed
        var target = Decide(chosen, s.WhatsAppPage, notice is null, notice is null ? null : ProgramOf(notice, browsers), Usual(), WebCalls.Instance.OpenTabs);
        AllowSetForegroundWindow(-1); // for the browser, as it has just been clicked
        if (target.IsOwn) showOwn();
        else if (target.Tab is { } tab && WebCalls.Instance.Show(tab, s.WhatsAppPage) is { } program) BringForward(program);
        else Start(target.Program, s.WhatsAppPage);
    }

    static void Start(string? program, string page)
    {
        if (Clean(page) is not { } address) address = Page;
        try { Process.Start(program is null ? new ProcessStartInfo(address) { UseShellExecute = true } : new ProcessStartInfo(program, [address]) { UseShellExecute = false })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { if (program is not null) Start(null, page); }
    }

    /// <summary>Windows doesn't always let a browser come to the front by itself.</summary>
    static void BringForward(string program)
    {
        bool IsIts(nint window) => program.Equals(Desktop.ProgramOf(window), StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < 15; i++)
        {
            Thread.Sleep(100);
            if (IsIts(GetForegroundWindow())) return;
        }
        var title = new StringBuilder(300);
        var with = Desktop.Windows(_ => true).Where(IsIts).FirstOrDefault(w => GetWindowTextW(w, title.Clear(), title.Capacity) > 0 && title.ToString().Contains("WhatsApp"));
        if (with == 0) return;
        if (IsIconic(with)) ShowWindow(with, 9 /* restore */);
        Desktop.GiveFocus(with);
    }

    /// <summary>The program of Windows' default browser.</summary>
    static string? Usual()
    {
        using var choice = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
        if (choice?.GetValue("ProgId") is not string id) return null;
        using var command = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command");
        return Browsers.ProgramIn(command?.GetValue(null) as string);
    }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("user32")] static extern bool ShowWindow(nint window, int how);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder text, int size);
}
