using System.IO;

namespace Dyna.App;

/// <summary>
/// Where something plays: a website or an app, by the name people know. Each can be kept from the audio island (<see cref="Settings.AudioOff"/>).
/// Which websites play something is never written down, only those that were switched off.
/// </summary>
static class AudioFrom
{
    /// <summary>Those with a switch of their own. The first that fits counts, so YouTube Music comes before YouTube.</summary>
    static readonly (string Name, string[] Sites)[] known =
    [
        ("YouTube Music", ["music.youtube.com"]), ("YouTube", ["youtube.com", "youtube-nocookie.com", "youtu.be"]), ("Instagram", ["instagram.com"]), ("TikTok", ["tiktok.com"]),
        ("Facebook", ["facebook.com"]), ("Twitch", ["twitch.tv"]), ("Spotify", ["spotify.com"]), ("Netflix", ["netflix.com"]), ("Prime Video", ["primevideo.com"]), ("Hotstar", ["hotstar.com"]),
        ("Reddit", ["reddit.com"]), ("X", ["x.com", "twitter.com"]), ("VLC", []),
    ];

    public static IEnumerable<string> Known => known.Select(k => k.Name);

    /// <summary>What plays now, also what is switched off. For the settings.</summary>
    public static IReadOnlyList<string> Playing { get; set; } = [];

    public static string NameOf(Media media)
    {
        if (media.Site.Length > 0)
        {
            var site = media.Site.ToLowerInvariant();
            return known.FirstOrDefault(k => k.Sites.Any(s => site == s || site.EndsWith("." + s))).Name ?? (site.StartsWith("www.") ? site[4..] : site);
        }
        var letters = Letters(media.App);
        // A single letter would be in every name.
        return known.FirstOrDefault(k => k.Name.Length > 2 && letters.Contains(Letters(k.Name))).Name ?? Short(media.App);
    }

    /// <summary>Of what Windows calls an app: "Foo.exe", or "Maker.Foo_8wekyb3d8bbwe!App" for one of the Store.</summary>
    static string Short(string app)
    {
        int id = app.IndexOf('!');
        if (id >= 0)
        {
            var package = app[..id].Split('_')[0];
            return app[(id + 1)..] is var name && name.Length > 0 && !name.Equals("App", StringComparison.OrdinalIgnoreCase) ? name : package[(package.LastIndexOf('.') + 1)..];
        }
        var file = Path.GetFileName(app);
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }

    static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    public static bool IsOff(Media media) => Settings.Current.AudioOff is { Count: > 0 } off && off.Contains(NameOf(media), StringComparer.OrdinalIgnoreCase);
}
