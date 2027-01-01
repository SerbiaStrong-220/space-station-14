// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Timing;

namespace Content.Server.SS220.Revenant;

/// <summary>
/// Contains a dormant revenant until it reforms, or the physical residue is destroyed.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RevenantResidueComponent : Component
{
    public EntityUid? Spirit;
    [AutoPausedField]
    public TimeSpan ReformAt;
    [AutoPausedField]
    public TimeSpan CheckWardAfter;
}
