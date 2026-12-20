using Dyna.Extensions;

namespace Dyna.Lenovo;

/// <summary>
/// The modes of Lenovo laptops. Legion, LOQ and IdeaPad Gaming have them in the firmware, which answers only administrators, so Dyna's
/// helper asks it. The others have Lenovo's power service. Built from other programs' sources, not yet tried on a Lenovo.
/// </summary>
public sealed class LenovoExtension : IExtension, ISystemModes
{
    static readonly bool gaming = new[] { "Legion", "LOQ", "IdeaPad Gaming" }.Any(s => Pc.Model.Contains(s, StringComparison.OrdinalIgnoreCase));
    readonly PowerService service = new();

    public string Name => "Lenovo";

    public string? WhyNot() => !Pc.Maker.Equals("LENOVO", StringComparison.OrdinalIgnoreCase) ? Reason.OtherBrand
        : gaming ? PowerHelper.Modes is null ? Reason.NotAllowed : null
        : service.Current() is null ? "Lenovo's power service was not found" : null;

    public ISystemModes Modes => gaming ? this : service;

    public IReadOnlyList<SystemMode> All { get; } = [new("quiet", "Quiet", ModeLook.Calm), new("balanced", "Balanced", ModeLook.Steady), new("performance", "Performance", ModeLook.Power)];
    public string? Current() => PowerHelper.Current();
    public void Set(string id) => PowerHelper.Set(id);
}
