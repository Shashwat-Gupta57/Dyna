using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>
/// Puts the Chrome extension next to Dyna and tells Chrome which program it may talk to. Adding it to Chrome is left to the user:
/// Chrome lets no setup do that, except from its Web Store, and even then it asks.
/// </summary>
static class BrowserSetup
{
    public const string Argument = "--browser", ExtensionId = "enhedofpfgicgpecppondfmadckipfep"; // follows from the key in manifest.json
    const string Host = "com.dyna.media", HostKey = @"Software\Google\Chrome\NativeMessagingHosts\" + Host; // Edge and Brave look there too
    static readonly string Link = Path.Combine(Installer.Folder, "DynaLink.exe"), Manifest = Path.Combine(Installer.Folder, Host + ".json");

    /// <summary>What is dragged into Chrome. Chrome keeps using it from here.</summary>
    public static readonly string Folder = Path.Combine(Installer.Folder, "Browser");

    public static string? Chrome
    {
        get
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var path = root.OpenSubKey(key);
                if (path?.GetValue(null) is string exe && File.Exists(exe)) return exe;
            }
            return null;
        }
    }

    /// <summary>Done again at every start, so that everything is right after an update.</summary>
    public static void Register()
    {
        Directory.CreateDirectory(Folder);
        var here = Assembly.GetExecutingAssembly();
        foreach (var name in here.GetManifestResourceNames().Where(n => n.StartsWith("Browser/")))
            Write(here, name, Path.Combine(Folder, name["Browser/".Length..]));
        Write(here, "DynaLink.exe", Link);
        File.WriteAllText(Manifest, JsonSerializer.Serialize(new
        {
            name = Host, description = "Dyna", path = Link, type = "stdio", allowed_origins = new[] { $"chrome-extension://{ExtensionId}/" },
        }));
        using var key = Registry.CurrentUser.CreateSubKey(HostKey);
        key.SetValue(null, Manifest);
    }

    static void Write(Assembly from, string resource, string path)
    {
        using var stream = from.GetManifestResourceStream(resource)!;
        var wanted = new byte[stream.Length];
        stream.ReadExactly(wanted);
        if (File.Exists(path))
        {
            if (File.ReadAllBytes(path).AsSpan().SequenceEqual(wanted)) return;
            // Chrome may be running it. A running exe can't be overwritten, but it can be moved.
            if (path == Link) File.Move(path, path + ".old", overwrite: true);
        }
        File.WriteAllBytes(path, wanted);
    }
}
