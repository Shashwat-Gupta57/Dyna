using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>
/// Puts the extension next to Dyna and tells the browsers which program it may talk to. Adding it is left to the user:
/// browsers let no setup do that, except from their stores, and even then they ask.
/// </summary>
static class BrowserSetup
{
    public const string Argument = "--browser", ExtensionId = "enhedofpfgicgpecppondfmadckipfep", FirefoxId = "dyna@shashwat-gupta57.github.io"; // the first follows from the key in manifest.json
    const string Host = "com.dyna.media";
    /// <summary>Where they look for such programs. Others of the Chromium family look at Chrome's or Chromium's place as well.</summary>
    static readonly string[] Chromium = [@"Google\Chrome", "Chromium", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser", "Vivaldi", @"Opera Software\Opera Stable"];
    static readonly string Link = Path.Combine(Installer.Folder, "DynaLink.exe");

    /// <summary>What is dragged into the browser, which keeps using it from here.</summary>
    public static readonly string Folder = Path.Combine(Installer.Folder, "Browser");

    /// <summary>Done again at every start, so that everything is right after an update.</summary>
    public static void Register()
    {
        Directory.CreateDirectory(Folder);
        foreach (var old in Directory.GetFiles(Installer.Folder, "DynaLink.exe*.old"))
            try { File.Delete(old); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still running
        var here = Assembly.GetExecutingAssembly();
        foreach (var name in here.GetManifestResourceNames().Where(n => n.StartsWith("Browser/")))
            Write(here, name, Path.Combine(Folder, name["Browser/".Length..]));
        Write(here, "DynaLink.exe", Link);
        // The two families let the extension in by different names.
        Tell(Host + ".json", Chromium, new { name = Host, description = "Dyna", path = Link, type = "stdio", allowed_origins = new[] { $"chrome-extension://{ExtensionId}/" } });
        Tell(Host + ".firefox.json", ["Mozilla"], new { name = Host, description = "Dyna", path = Link, type = "stdio", allowed_extensions = new[] { FirefoxId } });
    }

    /// <summary>Whether a browser still runs an older extension than the one it would find in <see cref="Folder"/> now.</summary>
    /// <param name="running">Null from those before 1.9.1, which don't tell.</param>
    public static bool IsOld(string? running)
    {
        try { return IsOld(running, File.ReadAllText(Path.Combine(Folder, "manifest.json"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; } // then reloading wouldn't help
    }

    internal static bool IsOld(string? running, string manifest)
    {
        using var json = JsonDocument.Parse(manifest);
        return Version.TryParse(json.RootElement.GetProperty("version").GetString(), out var ready) && (!Version.TryParse(running, out var now) || now < ready);
    }

    static void Tell(string file, string[] browsers, object manifest)
    {
        var path = Path.Combine(Installer.Folder, file);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest));
        foreach (var browser in browsers)
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\{browser}\NativeMessagingHosts\{Host}");
            key.SetValue(null, path);
        }
    }

    static void Write(Assembly from, string resource, string path)
    {
        using var stream = from.GetManifestResourceStream(resource)!;
        var wanted = new byte[stream.Length];
        stream.ReadExactly(wanted);
        if (File.Exists(path))
        {
            if (File.ReadAllBytes(path).AsSpan().SequenceEqual(wanted)) return;
            // A browser may be running it. A running exe can't be overwritten, but it can be moved. Those of earlier updates may be running too.
            if (path == Link) File.Move(path, $"{path}.{Guid.NewGuid():N}.old");
        }
        File.WriteAllBytes(path, wanted);
    }
}
