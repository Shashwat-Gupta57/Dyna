using System.IO;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>Browsers that share an engine take the same extension.</summary>
enum BrowserFamily { Chromium, Firefox, Unknown }

sealed record InstalledBrowser(string Name, string Exe, BrowserFamily Family)
{
    /// <summary>The extension has been heard from there.</summary>
    public bool IsAdded => Settings.Current.BrowsersAdded.Contains(Exe, StringComparer.OrdinalIgnoreCase)
        || Settings.Current.BrowserAdded && Path.GetFileName(Exe).Equals("chrome.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>How its entry in Windows' media controls begins, where that is known.</summary>
    public static string? WindowsName(string? exe) => Path.GetFileName(exe)?.ToLowerInvariant() switch
    {
        "chrome.exe" => "Chrome",
        "msedge.exe" => "MSEdge",
        "brave.exe" => "Brave",
        _ => null,
    };
}

/// <summary>Finds the browsers of this PC, also those nobody has heard of yet: every one enters itself in a list of Windows.</summary>
static class Browsers
{
    public static List<InstalledBrowser> Find()
    {
        const string list = @"SOFTWARE\Clients\StartMenuInternet";
        var found = new List<InstalledBrowser>();
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var all = root.OpenSubKey(list);
            foreach (var key in all?.GetSubKeyNames() ?? [])
            {
                using var browser = all!.OpenSubKey(key);
                using var command = browser?.OpenSubKey(@"shell\open\command");
                if (ProgramIn(command?.GetValue(null) as string) is not { } exe || !File.Exists(exe)) continue;
                if (FamilyOf(exe) is var family && family == BrowserFamily.Unknown) continue; // such as Internet Explorer
                if (found.Any(b => b.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) continue;
                found.Add(new(browser!.GetValue(null) as string is { Length: > 0 and < 60 } name ? name : Path.GetFileNameWithoutExtension(exe), exe, family));
            }
        }
        return [.. found.OrderBy(b => b.Name)];
    }

    internal static string? ProgramIn(string? command)
    {
        command = command?.Trim() ?? "";
        if (command.StartsWith('"')) return command.IndexOf('"', 1) is > 1 and var end ? command[1..end] : null;
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe < 0 ? null : command[..(exe + 4)];
    }

    /// <summary>By the engine's own files, next to the program or in the folder of its version.</summary>
    internal static BrowserFamily FamilyOf(string exe)
    {
        try
        {
            var folder = Path.GetDirectoryName(exe)!;
            if (File.Exists(Path.Combine(folder, "xul.dll"))) return BrowserFamily.Firefox;
            return Directory.GetDirectories(folder).Prepend(folder).Any(f => Directory.EnumerateFiles(f, "*_elf.dll").Any()) ? BrowserFamily.Chromium : BrowserFamily.Unknown;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return BrowserFamily.Unknown; }
    }
}
