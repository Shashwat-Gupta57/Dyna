using System.Diagnostics;
using System.IO;
using System.IO.Compression;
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
    /// <summary>Where a small update waits: next to the installed one, because it needs the same .NET.</summary>
    static readonly string Next = Path.Combine(Folder, "Dyna.new.exe");
    /// <summary>The .NET this copy runs on, from the folder of the exe. The build tells the exe the same path (Dyna.App.csproj).</summary>
    static readonly string Runtime = Path.Combine("runtime", Environment.Version.ToString(3));
    /// <summary>The small update that fits the .NET of the installed copy, or null when only the complete one does.</summary>
    public static string? SmallUpdate => Directory.Exists(Path.Combine(Folder, Runtime)) ? $"Dyna-update-{Environment.Version.ToString(3)}.zip" : null;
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

    /// <summary>What a folder lacks of another: files that aren't there, or were cut short.</summary>
    internal static IEnumerable<string> Missing(string from, string to) => Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(from, f)).Where(f => new FileInfo(Path.Combine(to, f)) is var there && (!there.Exists || there.Length != new FileInfo(Path.Combine(from, f)).Length));

    static string OwnRuntime => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, Runtime);

    /// <summary>Whether the installed copy of this version has all of its .NET. If not, opening the download again repairs it.</summary>
    public static bool IsWhole => !Directory.Exists(OwnRuntime) || !Missing(OwnRuntime, Path.Combine(Folder, Runtime)).Any();

    /// <summary>Unpacks a small update to where it can run. Returns the exe.</summary>
    public static string Unpack(string zip)
    {
        using var from = ZipFile.OpenRead(zip);
        (from.GetEntry("Dyna.exe") ?? throw new InvalidDataException("The update has no Dyna in it.")).ExtractToFile(Next, overwrite: true);
        return Next;
    }

    /// <summary>Takes away what an update leaves: the version before, the downloads, and .NET that nothing uses any more.</summary>
    public static void CleanUp(string downloads)
    {
        File.Delete(Exe + ".old");
        File.Delete(Next);
        if (Directory.Exists(downloads)) Directory.Delete(downloads, recursive: true);
        var own = Path.Combine(Folder, Runtime);
        if (!Directory.Exists(own)) return;
        foreach (var other in Directory.GetDirectories(Path.GetDirectoryName(own)!).Where(d => !d.Equals(own, StringComparison.OrdinalIgnoreCase))) Directory.Delete(other, recursive: true);
    }

    /// <summary>Takes a moment. The exe comes last: until then the version before is whole and works.</summary>
    public static void Copy()
    {
        Directory.CreateDirectory(Folder);
        var runtime = Path.Combine(Folder, Runtime);
        foreach (var file in Missing(OwnRuntime, runtime).ToList())
        {
            var to = Path.Combine(runtime, file);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            Retry(() => File.Copy(Path.Combine(OwnRuntime, file), to, overwrite: true));
        }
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
        key.SetValue("EstimatedSize", (int)(new DirectoryInfo(Folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024), RegistryValueKind.DWord);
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
