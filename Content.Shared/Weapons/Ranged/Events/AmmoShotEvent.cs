namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Raised on a gun when projectiles have been fired from it.
/// </summary>
public sealed class AmmoShotEvent : EntityEventArgs
{
    public List<EntityUid> FiredProjectiles = default!;

    //SS220-plasma-weapon-gas begin
    /// <summary>
    /// Number of successfully fired game ammo units, excluding spread projectiles.
    /// </summary>
    public int FiredAmmoCount;
    //SS220-plasma-weapon-gas end
}
