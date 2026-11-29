// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.IgnoreWield;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class IgnoreWieldOnEquipComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool IgnoreWeaponStats = true;
}
