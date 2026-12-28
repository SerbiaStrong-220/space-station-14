// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Timing;

namespace Content.Server.SS220.Revenant;

/// <summary>
/// A temporary poltergeist curse on a loose item. Each successful throw can damage at most one target.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(RevenantPossessedItemSystem))]
public sealed partial class RevenantPossessedItemComponent : Component
{
    public EntityUid Revenant;
    [AutoPausedField]
    public TimeSpan Expires;
    [AutoPausedField]
    public TimeSpan NextThrow;
    public int ThrowsLeft;
    public bool CanHit;
}
