// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Teleport.Systems;

namespace Content.Server.SS220.Teleport.Components;

[RegisterComponent, Access(typeof(TeleportToLinkedEntitySystem))]
public sealed partial class TeleportToLinkedEntityComponent : Component
{
    [DataField]
    public EntityUid? Destination;
}
