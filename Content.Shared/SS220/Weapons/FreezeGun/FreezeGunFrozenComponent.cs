// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Weapons.FreezeGun;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class FreezeGunFrozenComponent : Component
{
    [AutoPausedField]
    public TimeSpan EndTime;

    public EntityUid? IceVisual;
}
