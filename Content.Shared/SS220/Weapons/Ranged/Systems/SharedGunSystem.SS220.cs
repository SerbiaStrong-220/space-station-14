// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.SS220.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem : EntitySystem
{
    //SS220 weapon overhaul begin
    private void OnGunUsed(GunCycleRequestEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } user)
            return;

        if (!_hands.TryGetActiveItem(user, out var held))
            return;

        var gun = held.Value;
        if (!TryGetNetEntity(gun, out var netGun) || netGun is not { Valid: true })
            return;

        if (netGun != args.Gun || !HasComp<GunComponent>(gun))
            return;

        if (!_actionBlockerSystem.CanInteract(user, gun))
            return;

        if (!_actionBlockerSystem.CanUseHeldEntity(user, gun))
            return;

        if (_useDelay.IsDelayed(gun))
            return;

        if (TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber))
        {
            if (!_actionBlockerSystem.CanComplexInteract(user) ||
                (!chamber.CanRack && chamber.BoltClosed is null))
            {
                return;
            }

            CycleChamber((gun, chamber), user);
            _useDelay.TryResetDelay(gun);
            _interaction.DoContactInteraction(user, gun);
            return;
        }

        if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
        {
            if (!ballistic.Cycleable)
                return;

            ManualCycle((gun, ballistic), TransformSystem.GetMapCoordinates(gun), user);
            _useDelay.TryResetDelay(gun);
            _interaction.DoContactInteraction(user, gun);
            return;
        }

        if (!TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
            return;

        if (!_useDelay.TryResetDelay(gun))
            return;

        Cycle(revolver);
        UpdateAmmoCount(gun, prediction: false);
        Dirty(gun, revolver);
        _interaction.DoContactInteraction(user, gun);
    }

    /// <summary>
    /// Racks the chamber or toggles the bolt, depending on the ammo provider.
    /// </summary>
    private void CycleChamber(Entity<ChamberMagazineAmmoProviderComponent> gun, EntityUid user)
    {
        if (gun.Comp.CanRack)
            UseChambered(gun, gun.Comp, user);
        else
            ToggleBolt(gun, gun.Comp, user);
    }
    //SS220 weapon overhaul end
}
