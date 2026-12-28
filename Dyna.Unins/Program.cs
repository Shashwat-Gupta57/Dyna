using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dyna.Unins;

/// <summary>
/// Removes the program and keeps everything that belongs to the user: the settings.
/// Deletes only files it knows by name. /quiet asks nothing.
/// </summary>
static class Program
{
    const string Name = "Dyna";
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Dir = Path.Combine(Local, "Programs", Name);
    static readonly string Exe = Path.Combine(Dir, Name + ".exe");

    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        Application.EnableVisualStyles();

        // Only ever from the folder Dyna installs to, so a copy started elsewhere can't delete anything.
        if (!Same(Path.GetDirectoryName(Application.ExecutablePath)!, Dir))
            return Fail(quiet, "Dyna is not installed here. Uninstall it from Windows Settings, Apps, Installed apps.");

        if (!quiet && MessageBox.Show(
            "Remove Dyna from this computer?\n\nYour settings will be kept, the history of your screen time is deleted, and Windows shows its own notifications again.",
            "Uninstall Dyna", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return 1;

        if (!CloseDyna())
            return Fail(quiet, "Dyna is still running. Close it, then try again. Nothing was removed.");

        try
        {
            // The program first: if it can't be deleted, everything else stays and this can be run again.
            Retry(() => File.Delete(Exe));
            Retry(() => File.Delete(Exe + ".old"));
            Retry(() => File.Delete(Path.Combine(Dir, Name + ".new.exe"))); // an update that was about to be installed
            RemoveLink(Environment.SpecialFolder.Programs);
            RemoveLink(Environment.SpecialFolder.DesktopDirectory);
            RemoveAutostart();
            RemoveFromBrowsers();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or COMException)
        {
            return Fail(quiet, "Dyna could not be removed completely: " + e.Message + "\n\nTry again after restarting Windows.");
        }

        DeleteFolder(Path.Combine(Dir, "runtime"));
        DeleteFolder(Path.Combine(Local, Name, "setup"));
        DeleteFolder(Path.Combine(Local, Name, "power"));
        if (!quiet) RemoveHelper();
        DeleteFolder(Path.Combine(Local, Name, "update"));
        try { File.Delete(Path.Combine(Local, Name, "power.txt")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        DeleteFolder(Path.Combine(Local, Name, "screentime"));
        DeleteFolder(Path.Combine(Local, Name, "whatsapp")); // the sign-in of WhatsApp Web in the background
        try { File.Delete(Path.Combine(Local, Name, "recent-calls.json")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // Only if empty: it may hold extensions somebody added.
        try { Directory.Delete(Path.Combine(Local, Name)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // Libraries .NET unpacked from the exe.
        DeleteFolder(Path.Combine(Path.GetTempPath(), ".net", Name));
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name, throwOnMissingSubKey: false);

        if (!quiet)
            MessageBox.Show("Dyna was removed. Your settings were kept.", "Uninstall Dyna",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        DeleteSelf();
        return 0;
    }

    /// <summary>Asks, never kills: Dyna gives Windows its notifications back when it ends.</summary>
    static bool CloseDyna()
    {
        for (int i = 0; i < 120; i++)
        {
            if (!Running()) return true;
            // Signalled again each time: Dyna may still have been starting.
            if (EventWaitHandle.TryOpenExisting(@"Local\" + Name + ".Quit", out var quit))
                using (quit) quit.Set();
            Thread.Sleep(500);
        }
        return !Running();
    }

    static bool Running() => Process.GetProcessesByName(Name).Any(p =>
    {
        using (p)
        {
            try { return Same(p.MainModule!.FileName, Exe); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } // not ours, or just ended
        }
    });

    /// <summary>A link of the same name that opens something else is left alone.</summary>
    static void RemoveLink(Environment.SpecialFolder folder)
    {
        var path = Path.Combine(Environment.GetFolderPath(folder), Name + ".lnk");
        if (!File.Exists(path)) return;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        if (Same((string)shell.CreateShortcut(path).TargetPath, Exe)) File.Delete(path);
    }

    /// <summary>The extension itself stays in the browser's list until the user removes it there. Without its folder it does nothing.</summary>
    static void RemoveFromBrowsers()
    {
        const string host = "com.dyna.media";
        foreach (var browser in new[] { @"Google\Chrome", "Chromium", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser", "Vivaldi", @"Opera Software\Opera Stable", "Mozilla" })
            using (var key = Registry.CurrentUser.OpenSubKey($@"Software\{browser}\NativeMessagingHosts", writable: true))
                key?.DeleteSubKeyTree(host, throwOnMissingSubKey: false);
        var link = Path.Combine(Dir, "DynaLink.exe");
        // A browser runs it while something plays. It only passes messages on, so nothing is lost.
        foreach (var p in Process.GetProcessesByName("DynaLink"))
            using (p)
                try { if (p.MainModule!.FileName.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) p.Kill(); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { } // not ours, or just ended
        Retry(() => File.Delete(link));
        foreach (var old in Directory.GetFiles(Dir, "DynaLink.exe*.old")) Retry(() => File.Delete(old));
        Retry(() => File.Delete(Path.Combine(Dir, host + ".json")));
        Retry(() => File.Delete(Path.Combine(Dir, host + ".firefox.json")));
        DeleteFolder(Path.Combine(Dir, "Browser"));
    }

    /// <summary>The services for system modes and the power button, where there are any. Windows asks for permission, as it did when it was installed.</summary>
    static void RemoveHelper()
    {
        foreach (var (name, how) in new[] { ("DynaPower.exe", "/uninstall"), ("DynaButton.exe", "/uninstall-button") })
        {
            var helper = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? "", "Dyna", name);
            if (!File.Exists(helper)) continue;
            try { Process.Start(new ProcessStartInfo(helper, how) { UseShellExecute = true, Verb = "runas" })?.WaitForExit(); }
            catch (System.ComponentModel.Win32Exception) { } // not allowed: it stays, and does nothing unless it is asked
        }
    }

    static void RemoveAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        if (key?.GetValue(Name) is string command && command.IndexOf(Exe, StringComparison.OrdinalIgnoreCase) >= 0) key.DeleteValue(Name);
    }

    static void DeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // leftovers in temporary folders do no harm
    }

    static void Retry(Action action)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (Exception e) when (i < 20 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(250); }
        }
    }

    /// <summary>A running exe can't delete itself, so the command prompt does it a moment later. The folder goes only if empty.</summary>
    static void DeleteSelf() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        // Relative names, so no unusual character in the user's folder can end up in the command.
        $"/c ping -n 3 127.0.0.1 >nul & del /f /q {Name}\\unins.exe & rd {Name}")
    {
        WorkingDirectory = Path.GetDirectoryName(Dir)!, CreateNoWindow = true, UseShellExecute = false,
    });

    static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    static int Fail(bool quiet, string message)
    {
        if (!quiet) MessageBox.Show(message, "Uninstall Dyna", MessageBoxButtons.OK, MessageBoxIcon.Error);
        return 2;
    }
}
