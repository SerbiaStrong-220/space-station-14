// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Frozen;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class FrozenComponent : Component
{
    [AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>Client-side ice shell attached to this entity.</summary>
    public EntityUid? IceVisual;
}
