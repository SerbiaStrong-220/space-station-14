// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Shared.SS220.Teleport.Triggers;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class UserInterfaceTeleportTriggerComponent : Component
{
    [DataField(required: true, customTypeSerializer: typeof(EnumSerializer))]
    public Enum UiKey = default!;

    [DataField, AutoNetworkedField]
    public LocId? WindowTitle;

    [DataField, AutoNetworkedField]
    public LocId? WindowHint;
}
