// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Vampire.Components;

/// <summary>
/// Records the Cainites' own participants for the round-end report.
/// </summary>
[RegisterComponent]
public sealed partial class VampireRuleComponent : Component
{
    [DataField]
    public Dictionary<EntityUid, string> Vampires = [];
}
