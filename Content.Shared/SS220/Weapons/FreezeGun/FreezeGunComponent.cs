// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Weapons.FreezeGun;

[RegisterComponent]
[NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class FreezeGunComponent : Component
{
    public const int MinDurationSeconds = 5;
    public const int MaxDurationSeconds = 30;

    [DataField, AutoNetworkedField]
    public TimeSpan FreezeDuration = TimeSpan.FromSeconds(MinDurationSeconds);
}
