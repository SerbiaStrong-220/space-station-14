// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Weapons.Ranged;

/// <summary>
///     Requests cycling the gun that was in the active hand when the input was sent.
/// </summary>
[NetSerializable, Serializable]
public sealed class GunCycleRequestEvent(NetEntity gun) : EntityEventArgs
{
    public readonly NetEntity Gun = gun;
}
