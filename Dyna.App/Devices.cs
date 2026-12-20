using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Devices.Enumeration;

namespace Dyna.App;

/// <summary>In the order the island shows them.</summary>
public enum DeviceKind { Earbuds, Headphones, Headset, Microphone, Speaker, Keyboard, Mouse, Gamepad, Pen, Phone, Tablet, Computer, Watch, Screen, Car, Printer, Other }

/// <summary>What the user said about a device. Icon is a name from Device.Library and wins over the one of the kind.</summary>
public sealed record DeviceChoice(DeviceKind? Kind, string? Icon);

/// <param name="Sure">False when what it says about itself fits several kinds.</param>
sealed partial record Device(string Name, bool Connected, DeviceKind Guess, bool Sure)
{
    static readonly Dictionary<DeviceKind, string> Glyphs = new()
    {
        [DeviceKind.Earbuds] = "\uF4C0", [DeviceKind.Headphones] = "\uE7F6", [DeviceKind.Headset] = "\uE95B", [DeviceKind.Microphone] = "\uE720", [DeviceKind.Speaker] = "\uE7F5",
        [DeviceKind.Keyboard] = "\uE92E", [DeviceKind.Mouse] = "\uE962", [DeviceKind.Gamepad] = "\uE7FC", [DeviceKind.Pen] = "\uEDC6", [DeviceKind.Phone] = "\uE8EA", [DeviceKind.Tablet] = "\uE70A",
        [DeviceKind.Computer] = "\uE7F8", [DeviceKind.Watch] = "\uE916", [DeviceKind.Screen] = "\uE7F4", [DeviceKind.Car] = "\uE804", [DeviceKind.Printer] = "\uE749", [DeviceKind.Other] = "\uE702",
    };

    /// <summary>Icons for any device. The names are kept in the settings.</summary>
    public static readonly IReadOnlyDictionary<string, string> Library = new Dictionary<string, string>
    {
        ["Star"] = "\uE734", ["Heart"] = "\uEB51", ["Lightning"] = "\uE945", ["Flame"] = "\uECAD", ["Sparkles"] = "\uE794",
        ["Sun"] = "\uE706", ["Moon"] = "\uE708", ["Music"] = "\uE8D6", ["Smile"] = "\uE76E", ["Robot"] = "\uE99A",
        ["Cup"] = "\uEC32", ["Home"] = "\uE80F", ["Work"] = "\uE821", ["Study"] = "\uE7BE", ["Art"] = "\uE790",
    };

    DeviceChoice? Choice => Settings.Current.Devices.GetValueOrDefault(Name);
    public bool IsChosen => Choice is not null;
    public bool NeedsAnswer => !Sure && !IsChosen;
    public DeviceKind Kind => Choice?.Kind ?? Guess;
    public string? Icon => Choice?.Icon is { } icon && Library.ContainsKey(icon) ? icon : null;
    public string Glyph => Icon is { } icon ? Library[icon] : GlyphOf(Kind);

    public static string GlyphOf(DeviceKind kind) => kind == DeviceKind.Earbuds && !hasEarbuds.Value ? Glyphs[DeviceKind.Headphones] : Glyphs[kind];

    /// <summary>One of the newer icons, which an older Windows 11 may not have.</summary>
    static readonly Lazy<bool> hasEarbuds = new(() => new Typeface("Segoe Fluent Icons").TryGetGlyphTypeface(out var font) && font.CharacterToGlyphMap.ContainsKey(0xF4C0));

    /// <summary>
    /// Earbuds, headphones, headsets and wireless microphones mostly all call themselves a headset, so for sound the name comes first.
    /// </summary>
    /// <param name="major">Of a classic device, with minor: the Bluetooth "class of device".</param>
    /// <param name="appearance">Of a low energy device.</param>
    public static (DeviceKind Kind, bool Sure) Identify(string name, int? major, int? minor, int? appearance)
    {
        (DeviceKind Kind, bool Sure)? told = (appearance >> 6, appearance) switch
        {
            (_, 961) => (DeviceKind.Keyboard, true),
            (_, 962) => (DeviceKind.Mouse, true),
            (_, 963 or 964) => (DeviceKind.Gamepad, true),
            (_, 965 or 967) => (DeviceKind.Pen, true),
            (_, 0x941) => (DeviceKind.Earbuds, true),
            (_, 0x942) => (DeviceKind.Headset, false),
            (_, 0x943) => (DeviceKind.Headphones, true),
            (1, _) => (DeviceKind.Phone, true),
            (2, _) => (DeviceKind.Computer, true),
            (3, _) => (DeviceKind.Watch, true),
            (5, _) => (DeviceKind.Screen, true),
            (0x21, _) => (DeviceKind.Speaker, true),
            (0x22, _) => (DeviceKind.Microphone, true),
            (0x25, _) => (DeviceKind.Headphones, false),
            _ => (major, minor) switch
            {
                (1, 7) => (DeviceKind.Tablet, true),
                (1, _) => (DeviceKind.Computer, true),
                (2, _) => (DeviceKind.Phone, true),
                (4, 4) => (DeviceKind.Microphone, true),
                (4, 5) => (DeviceKind.Speaker, false),
                (4, 6) => (DeviceKind.Headphones, false),
                (4, 8) => (DeviceKind.Car, true),
                (4, 9 or 14 or 15) => (DeviceKind.Screen, true),
                (4, _) => (DeviceKind.Headset, false),
                (5, { } m) when (m & 0x10) != 0 => (DeviceKind.Keyboard, true), // also with a touchpad
                (5, { } m) when (m & 0x20) != 0 => (DeviceKind.Mouse, true),
                (5, 1 or 2) => (DeviceKind.Gamepad, true),
                (5, 5 or 7) => (DeviceKind.Pen, true),
                (6, { } m) when (m & 0x20) != 0 => (DeviceKind.Printer, true),
                (7, 1) => (DeviceKind.Watch, true),
                _ => null,
            },
        };
        if (told is { Sure: true } sure) return sure;
        foreach (var (kind, words) in Names)
            if (words.IsMatch(name)) return (kind, true);
        return told ?? (DeviceKind.Other, false);
    }

    /// <summary>The first that fits. "Wireless" and brand names alone say nothing: most brands make several kinds.</summary>
    static readonly (DeviceKind, Regex)[] Names =
    [
        (DeviceKind.Earbuds, Buds()), (DeviceKind.Microphone, Microphones()), (DeviceKind.Speaker, Speakers()), (DeviceKind.Headphones, Phones()), (DeviceKind.Headset, Headsets()),
        (DeviceKind.Keyboard, Keyboards()), (DeviceKind.Mouse, Mice()), (DeviceKind.Gamepad, Gamepads()), (DeviceKind.Watch, Watches()),
    ];

    [GeneratedRegex(@"buds\b|ear(bud|pod)|air\s?pods(?!\s*max)|airdopes|\btws\b|\bwf-|true wireless|nothing ear|powerbeats pro", RegexOptions.IgnoreCase)] private static partial Regex Buds();
    [GeneratedRegex(@"\bmic(s|\d*)\b|microphone|lavalier", RegexOptions.IgnoreCase)] private static partial Regex Microphones();
    [GeneratedRegex(@"speaker|sound\s?bar|boombox|soundlink|homepod|megaboom|\bjbl (flip|charge|go|clip|xtreme|pulse)\b", RegexOptions.IgnoreCase)] private static partial Regex Speakers();
    [GeneratedRegex(@"head\s?phone|air\s?pods\s*max|\bwh-|rockerz|quietcomfort", RegexOptions.IgnoreCase)] private static partial Regex Phones();
    [GeneratedRegex(@"headset|hands-?free", RegexOptions.IgnoreCase)] private static partial Regex Headsets();
    [GeneratedRegex(@"keyboard", RegexOptions.IgnoreCase)] private static partial Regex Keyboards();
    [GeneratedRegex(@"\bmouse\b", RegexOptions.IgnoreCase)] private static partial Regex Mice();
    [GeneratedRegex(@"controller|gamepad|joy-?con|dualsense|dualshock", RegexOptions.IgnoreCase)] private static partial Regex Gamepads();
    [GeneratedRegex(@"\bwatch\b", RegexOptions.IgnoreCase)] private static partial Regex Watches();
}

/// <summary>
/// The paired Bluetooth devices. Windows tells when one connects. Everything here runs on the window thread.
/// A device is known by its name: a headset has one entry for each kind of Bluetooth, and a mouse a new address after every pairing.
/// </summary>
static class Devices
{
    const string IsConnected = "System.Devices.Aep.IsConnected", Major = "System.Devices.Aep.Bluetooth.Cod.Major", Minor = "System.Devices.Aep.Bluetooth.Cod.Minor", Appearance = "System.Devices.Aep.Bluetooth.Le.Appearance";
    /// <summary>Without the last part, Windows would search the air for new devices all the time.</summary>
    const string Paired = """(System.Devices.Aep.ProtocolId:="{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}" OR System.Devices.Aep.ProtocolId:="{bb7bb05e-5972-42b5-94fc-76eaa7084d49}") AND (System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True OR System.Devices.Aep.Bluetooth.IssueInquiry:=System.StructuredQueryType.Boolean#False)""";

    static readonly Dictionary<string, DeviceInformation> found = [];
    static readonly Arrivals arrivals = new();
    static DeviceWatcher? watcher; // kept, or it would be collected
    static bool complete;

    public static IReadOnlyList<Device> All { get; private set; } = [];
    public static event Action? Changed;
    /// <summary>It has just connected, and that is worth showing.</summary>
    public static event Action<Device>? Arrived;

    /// <summary>What the island shows.</summary>
    public static IEnumerable<Device> Shown => Settings.Current.ShowDevices ? All.Where(d => d.Connected).OrderBy(d => d.Kind).ThenBy(d => d.Name) : [];

    public static void Start()
    {
        var window = Dispatcher.CurrentDispatcher;
        void Then(Action action) => window.BeginInvoke(() => { action(); Refresh(); });
        (complete, watcher) = (false, DeviceInformation.CreateWatcher(Paired, [IsConnected, Major, Minor, Appearance], DeviceInformationKind.AssociationEndpoint));
        watcher.Added += (_, d) => Then(() => found[d.Id] = d);
        watcher.Updated += (_, d) => Then(() => { if (found.TryGetValue(d.Id, out var known)) known.Update(d); });
        watcher.Removed += (_, d) => Then(() => found.Remove(d.Id));
        watcher.EnumerationCompleted += (_, _) => Then(() => complete = true);
        // Only when Windows ends it, for example because its Bluetooth service was restarted.
        watcher.Stopped += async (_, _) =>
        {
            await Task.Delay(5000);
            _ = window.BeginInvoke(() => { found.Clear(); Start(); });
        };
        watcher.Start();
    }

    static void Refresh()
    {
        if (!complete) return;
        var now = Merge(found.Values.Where(d => d.Pairing.IsPaired).Select(d =>
        {
            int? Number(string key) => d.Properties.TryGetValue(key, out var value) && value is not null ? Convert.ToInt32(value) : null;
            var (kind, sure) = Device.Identify(d.Name, Number(Major), Number(Minor), Number(Appearance));
            return new Device(d.Name, d.Properties.TryGetValue(IsConnected, out var on) && on is true, kind, sure);
        }));
        if (now.SequenceEqual(All)) return;
        All = now;
        var news = arrivals.News([.. All.Where(d => d.Connected).Select(d => (d.Name, Sleeps: d.Kind is DeviceKind.Mouse or DeviceKind.Keyboard or DeviceKind.Gamepad or DeviceKind.Pen))], Environment.TickCount64);
        Changed?.Invoke();
        if (Settings.Current.ShowDevices && All.FirstOrDefault(d => news.Contains(d.Name)) is { } arrived) Arrived?.Invoke(arrived);
    }

    internal static List<Device> Merge(IEnumerable<Device> entries) =>
        [.. entries.Where(d => d.Name.Length > 0).GroupBy(d => d.Name).Select(g => g.OrderByDescending(d => d.Sure).First() with { Connected = g.Any(d => d.Connected) }).OrderBy(d => d.Name)];
}
