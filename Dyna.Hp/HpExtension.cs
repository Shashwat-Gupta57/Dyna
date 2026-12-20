using Dyna.Extensions;

namespace Dyna.Hp;

/// <summary>
/// The modes of HP laptops, through Dyna's helper: HP's firmware answers only administrators. Which modes there are, and their
/// values, depends on the mainboard: see Dyna.Power/Firmware.cs. Built from other programs' sources, not yet tried on an HP.
/// </summary>
public sealed class HpExtension : IExtension, ISystemModes
{
    static readonly SystemMode[] Known =
    [
        new("quiet", "Quiet", ModeLook.Calm), new("cool", "Cool", ModeLook.Calm), new("balanced", "Balanced", ModeLook.Steady), new("performance", "Performance", ModeLook.Power),
    ];

    public string Name => "HP";

    public string? WhyNot() => !Pc.Maker.Equals("HP", StringComparison.OrdinalIgnoreCase) && !Pc.Maker.StartsWith("Hewlett", StringComparison.OrdinalIgnoreCase) ? Reason.OtherBrand
        : PowerHelper.Modes is null ? Reason.NotAllowed : null;

    public ISystemModes Modes => this;
    public IReadOnlyList<SystemMode> All => [.. Known.Where(k => PowerHelper.Modes?.Contains(k.Id) == true)];
    public string? Current() => PowerHelper.Current();
    public void Set(string id) => PowerHelper.Set(id);
}
