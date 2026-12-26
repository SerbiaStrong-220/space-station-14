// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Whitelist;

namespace Content.Shared.SS220.Teleport.Triggers;

/// <summary>
/// Requests teleportation of entities hit by this item while it is being thrown.
/// </summary>
[RegisterComponent]
public sealed partial class ThrownHitTeleportTriggerComponent : Component
{
    /// <summary>
    /// Entities that can be teleported on impact. Dead mobs and the thrower are always excluded.
    /// </summary>
    [DataField]
    public EntityWhitelist? TargetWhitelist;
}
