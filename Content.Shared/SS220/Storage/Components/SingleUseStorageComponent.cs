// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Storage.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SingleUseStorageComponent : Component
{
    [DataField]
    public List<EntProtoId> Contents = new();

    [DataField, AutoNetworkedField]
    public bool Filled;

    [DataField, AutoNetworkedField]
    public bool Used;

    // Only this entity may enter the container during synchronous initial filling.
    public EntityUid? InitializingItem;
}
