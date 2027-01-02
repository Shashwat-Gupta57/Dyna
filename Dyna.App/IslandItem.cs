namespace Dyna.App;

/// <summary>An island that should be on screen. They stand next to each other, and the key tells one from another.</summary>
abstract record IslandItem(string Key)
{
    public IslandKind Kind => this switch
    {
        StatusItem or AudioItem { Panel: true } => IslandKind.Status,
        AudioItem => IslandKind.Audio,
        CallItem or RecentCallsItem => IslandKind.Calls,
        TimerItem => IslandKind.Timers,
        SensorItem => IslandKind.Sensors,
        ArrivalItem { Arrival.IsAlert: true } => IslandKind.Sensors,
        ArrivalItem => IslandKind.Charging,
        ShareItem => IslandKind.Sharing,
        _ => IslandKind.Notifications,
    };
}

/// <param name="Panel">Expanded: the control panel.</param>
sealed record StatusItem(bool Panel) : IslandItem(Name)
{
    public const string Name = "status";
}

/// <param name="Panel">The expanded status island is open in its place.</param>
sealed record AudioItem(Media Media, bool Open, bool Panel) : IslandItem(Media.Source);

sealed record ArrivalItem(Arrival Arrival) : IslandItem("arrival " + Arrival.Name);

sealed record NoticeItem(Notice Notice, bool Open, IReadOnlyList<string> Buttons) : IslandItem(KeyOf(Notice))
{
    public static string KeyOf(Notice notice) => "notice " + notice.Id;
}

/// <summary>Files for the phone: where to drop them, and how far they are.</summary>
sealed record ShareItem(IReadOnlyList<Phone.ShareState> Rows) : IslandItem(Name)
{
    public const string Name = "share";
}

/// <summary>A call of WhatsApp, or of another app that tells Windows about it.</summary>
/// <param name="Open">With the buttons, while talking.</param>
/// <param name="Outputs">With the speakers and headphones to choose from.</param>
sealed record CallItem(Call Call, bool Open, bool Outputs = false) : IslandItem(Name)
{
    public const string Name = "call";
}

/// <summary>The notifications in Windows' list, opened with the bell.</summary>
sealed record RecentItem(IReadOnlyList<Notice> Notices) : IslandItem(Name)
{
    public const string Name = "recent";
}

/// <summary>The calls Dyna has seen, opened with the phone in the expanded status island.</summary>
sealed record RecentCallsItem(IReadOnlyList<PastCall> Calls) : IslandItem(Name)
{
    public const string Name = "recent calls";
}

/// <summary>Apps that use the microphone, the camera or the location.</summary>
sealed record SensorItem(IReadOnlyList<SensorUse> Uses, bool Open) : IslandItem(Name)
{
    public const string Name = "sensors";
}

/// <summary>A focus session or a timer of the Clock app.</summary>
sealed record TimerItem(Countdown Countdown, bool Open) : IslandItem(Countdown.Key);

/// <summary>What the island says for a moment.</summary>
/// <param name="State">"Connected" or "Disconnected". Null for the charger, which shows the battery, with a light around the island.</param>
/// <param name="IsAlert">Of a sensor, such as a hot processor.</param>
sealed record Arrival(string Glyph, string Name, string? State, bool IsAlert = false)
{
    public static readonly Arrival Power = new("\uE945", "", null);
    public bool Charger => State is null;
}
