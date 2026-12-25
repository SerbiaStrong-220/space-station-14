// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Weapons.FreezeGun;

[RegisterComponent]
[NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FreezeGunComponent : Component
{
    public const int MinDurationSeconds = 5;
    public const int MaxDurationSeconds = 30;

    [DataField, AutoNetworkedField]
    public int FreezeDurationSeconds = 5;
}
