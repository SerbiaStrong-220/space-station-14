// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Timing;

namespace Content.Server.SS220.Revenant;

/// <summary>
/// Tracks temporary holy suppression and the single reformation available to this spirit.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RevenantCounterplayComponent : Component
{
    [AutoPausedField]
    public TimeSpan SuppressedUntil;

    [AutoPausedField]
    public TimeSpan CheckWardAfter;

    /// <summary>
    /// End of the passive aura from qualifying reveals, independent of free manifestation or holy suppression.
    /// </summary>
    [AutoPausedField]
    public TimeSpan AuraUntil;
    public bool ReformationSpent;
    public EntityUid? Residue;
}
