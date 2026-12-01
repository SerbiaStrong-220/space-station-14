// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System;

namespace Content.Server.SS220.Weapons.FreezeGun;

[RegisterComponent]
public sealed partial class FreezeGunFrozenComponent : Component
{
    public TimeSpan EndTime;
    public EntityUid? IceVisual;
}
