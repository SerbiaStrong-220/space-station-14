// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.IgnoreWield;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class IgnoreWieldOnEquipComponent : Component
{
    /// <summary>
    ///     Whether the weapon's wield-related stats should be ignored.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IgnoreWeaponStats = true;
}
