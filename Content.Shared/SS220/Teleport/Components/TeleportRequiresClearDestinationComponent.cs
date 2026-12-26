// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Physics;

namespace Content.Shared.SS220.Teleport.Components;

[RegisterComponent]
public sealed partial class TeleportRequiresClearDestinationComponent : Component
{
    [DataField]
    public CollisionGroup CollisionMask = CollisionGroup.MobMask;

    [DataField]
    public LocId? BlockedPopup;
}
