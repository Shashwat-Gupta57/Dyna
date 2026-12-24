using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>
/// Installs for the current user, without administrator rights: the program folder, the Start menu and desktop links,
/// and the entry in Windows' installed apps. The same way as Snipper; unins.exe (Dyna.Unins) takes the same things away again.
/// </summary>
static class Installer
{
    public const string AfterArgument = "--after", InstalledArgument = "--installed", FailedArgument = "--update-failed";
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Dyna");
    public static readonly string Exe = Path.Combine(Folder, "Dyna.exe");
    const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Dyna";
    static readonly string Unins = Path.Combine(Folder, "unins.exe");

    /// <summary>False in debug builds, which run where they are and leave the installed copy alone.</summary>
#if DEBUG
    public static bool Enabled => false;
#else
    public static bool Enabled => true;
#endif

    public static Version Current { get; } = Three(Assembly.GetExecutingAssembly().GetName().Version!);

    internal static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    static bool InFolder => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);
    public static bool IsInstalledCopy => Enabled && InFolder;
    public static bool NeedsInstall => Enabled && !InFolder;

    /// <summary>Version of the installed copy, or null.</summary>
    public static Version? InstalledVersion =>
        File.Exists(Exe) && Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion, out var v) ? Three(v) : null;

    /// <summary>
    /// .NET unpacks a few libraries of Dyna.exe into Temp, into a new folder for every version, and leaves the old ones. Takes those away.
    /// </summary>
    /// <param name="libraries">Where this copy has its own. Nothing is done when they aren't in .NET's folder for Dyna.</param>
    internal static void CleanTemp(IEnumerable<string> libraries)
    {
        var own = libraries.Select(Path.TrimEndingDirectorySeparator).FirstOrDefault(d => Path.GetDirectoryName(d) is { } all && Path.GetFileName(all) == "Dyna" && Path.GetFileName(Path.GetDirectoryName(all)) == ".net");
        if (own is null) return;
        try
        {
            foreach (var old in Directory.GetDirectories(Path.GetDirectoryName(own)!).Where(d => !string.Equals(Path.GetFileName(d), Path.GetFileName(own), StringComparison.OrdinalIgnoreCase)))
                try
                {
                    // Another copy may be running from it: then it keeps all of its files.
                    foreach (var file in Directory.GetFiles(old, "*", SearchOption.AllDirectories)) using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    Directory.Delete(old, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next time
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Takes a moment.</summary>
    public static void Copy()
    {
        Directory.CreateDirectory(Folder);
        Replace(Environment.ProcessPath!, Exe);
    }

    /// <summary>Links are only made the first time, so deleted ones stay deleted.</summary>
    /// <param name="autostart">Null leaves it as it is, when a newer version replaces an older one.</param>
    public static void Finish(bool firstTime, bool desktop, bool? autostart)
    {
        Register();
        if (firstTime) Shortcuts.Create(Environment.SpecialFolder.Programs, Exe);
        if (autostart is { } on) Autostart.Set(on, Exe);
        if (desktop) Shortcuts.Create(Environment.SpecialFolder.DesktopDirectory, Exe);
    }

    /// <summary>
    /// Writes unins.exe and the installed apps entry. Done at every start of the installed copy,
    /// so that both are right after an update.
    /// </summary>
    public static void Register()
    {
        using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("unins.exe")!)
        using (var to = File.Create(Unins))
            from.CopyTo(to);

        using var key = Registry.CurrentUser.CreateSubKey(Entry);
        key.SetValue("DisplayName", "Dyna");
        key.SetValue("DisplayVersion", Current.ToString());
        key.SetValue("Publisher", "Shashwat-Gupta57");
        key.SetValue("DisplayIcon", Exe);
        key.SetValue("InstallLocation", Folder);
        key.SetValue("UninstallString", $"\"{Unins}\"");
        key.SetValue("QuietUninstallString", $"\"{Unins}\" /quiet");
        key.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    /// <summary>Starts the installed copy, which waits until this process has gone.</summary>
    public static void StartInstalled(params string[] arguments) =>
        Process.Start(Exe, [AfterArgument, Environment.ProcessId.ToString(), .. arguments]).Dispose();

    public static bool WaitForExit(int process)
    {
        try
        {
            using var p = Process.GetProcessById(process);
            return p.WaitForExit(30_000);
        }
        catch (ArgumentException) { return true; } // already gone
    }

    /// <summary>Copies an exe over another, and puts the old one back if that fails.</summary>
    public static void Replace(string source, string target)
    {
        var old = target + ".old";
        bool existed = File.Exists(target);
        if (existed) Retry(() => File.Move(target, old, overwrite: true)); // antivirus may still hold the file
        try { Retry(() => File.Copy(source, target, overwrite: true)); }
        catch
        {
            if (existed) File.Move(old, target, overwrite: true);
            else File.Delete(target);
            throw;
        }
    }

    static void Retry(Action action)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (Exception e) when (i < 20 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(250); }
        }
    }
}

static class Shortcuts
{
    static dynamic Shell() => Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;

    public static void Create(Environment.SpecialFolder folder, string target)
    {
        var link = Shell().CreateShortcut(Path.Combine(Environment.GetFolderPath(folder), "Dyna.lnk"));
        link.TargetPath = target;
        link.Description = "A dynamic island for Windows";
        link.Save();
    }
}
