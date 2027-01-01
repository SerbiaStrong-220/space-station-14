// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Hands;
using Content.Shared.Popups;
using Content.Shared.SS220.Weapons.Ranged;
using Content.Shared.SS220.Weapons.Ranged.Components;
using Content.Shared.SS220.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Weapons.Ranged.Systems;

public sealed partial class GasWeaponSystem : SharedGasWeaponSystem
{
    [Dependency] private GasTankSystem _gasTank = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GasWeaponComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<GasWeaponComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<GasWeaponComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<GasWeaponComponent, GotEquippedHandEvent>(OnEquipped);
        SubscribeLocalEvent<GasWeaponComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<GasTankComponent, GasWeaponTankUpdatedEvent>(OnTankUpdated);
    }

    protected override void OnShootAttempt(Entity<GasWeaponComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled)
            return;

        var available = CheckBudget(ent, out var status);
        SetBudget(ent, available, status);

        if (available > 0)
            return;

        args.Cancel();
        if (_timing.CurTime < ent.Comp.NextEmptyFeedback)
            return;

        ent.Comp.NextEmptyFeedback = _timing.CurTime + TimeSpan.FromSeconds(1);
        _popup.PopupEntity(Loc.GetString(status == GasWeaponGasStatus.Contaminated
            ? "gas-gun-fired-contaminated"
            : "gas-gun-fired-empty"), ent.Owner, args.User);
    }

    protected override int GetAvailableShots(Entity<GasWeaponComponent> ent)
    {
        return CheckBudget(ent, out _);
    }

    private int CheckBudget(Entity<GasWeaponComponent> ent, out GasWeaponGasStatus status)
    {
        status = GasWeaponGasStatus.Empty;
        if (ent.Comp.GasUsage <= 0f)
        {
            status = GasWeaponGasStatus.Ready;
            return int.MaxValue;
        }

        var wrongGas = 0f;

        if (GetGas(ent) is not { } tank)
            return 0;

        for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
        {
            if (i != (int) ent.Comp.GasType)
                wrongGas += tank.Comp.Air.GetMoles(i);
        }

        if (wrongGas > 0f)
        {
            status = GasWeaponGasStatus.Contaminated;
            return 0;
        }

        var available = Math.Floor((double) (tank.Comp.Air.GetMoles(ent.Comp.GasType) / ent.Comp.GasUsage));
        status = available > 0 ? GasWeaponGasStatus.Ready : GasWeaponGasStatus.Empty;
        return (int) Math.Min(available, int.MaxValue);
    }

    private void SetBudget(Entity<GasWeaponComponent> ent, int budget, GasWeaponGasStatus status)
    {
        if (ent.Comp.AvailableShots != budget)
        {
            ent.Comp.AvailableShots = budget;
            DirtyField(ent.Owner, ent.Comp, nameof(GasWeaponComponent.AvailableShots));
        }

        if (ent.Comp.GasStatus != status)
        {
            ent.Comp.GasStatus = status;
            DirtyField(ent.Owner, ent.Comp, nameof(GasWeaponComponent.GasStatus));
        }
    }

    private void Refresh(Entity<GasWeaponComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        var budget = CheckBudget(ent, out var status);
        SetBudget(ent, budget, status);
    }

    private void OnStartup(Entity<GasWeaponComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnInserted(Entity<GasWeaponComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        Refresh(ent);
    }

    private void OnRemoved(Entity<GasWeaponComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        Refresh(ent);
    }

    private void OnEquipped(Entity<GasWeaponComponent> ent, ref GotEquippedHandEvent args)
    {
        Refresh(ent);
    }

    private void OnTankUpdated(Entity<GasTankComponent> tank, ref GasWeaponTankUpdatedEvent args)
    {
        var weaponTank = false;
        if (TryComp<GasWeaponComponent>(tank, out var internalWeapon) && internalWeapon.InternalTank)
        {
            Refresh((tank.Owner, internalWeapon));
            weaponTank = true;
        }

        if (_containers.TryGetContainingContainer((tank.Owner, null, null), out var slot) &&
            TryComp<GasWeaponComponent>(slot.Owner, out var weapon) &&
            !weapon.InternalTank && slot.ID == weapon.TankSlotId)
        {
            Refresh((slot.Owner, weapon));
            weaponTank = true;
        }

        if (weaponTank)
            _gasTank.UpdateUserInterfaceIfPressureChanged(tank);
    }

    private void OnAmmoShot(Entity<GasWeaponComponent> ent, ref AmmoShotEvent args)
    {
        if (args.FiredAmmoCount <= 0 || ent.Comp.GasUsage <= 0f || GetGas(ent) is not { } tank)
            return;

        _gasTank.RemoveAir(tank, ent.Comp.GasUsage * args.FiredAmmoCount);
    }

    protected override void ReleaseGas(Entity<GasWeaponComponent> ent, Entity<GasTankComponent> tank)
    {
        var removed = _gasTank.RemoveAir(tank, tank.Comp.Air.TotalMoles);
        var environment = _atmosphere.GetContainingMixture(ent.Owner, false, true);
        if (environment != null && removed != null)
            _atmosphere.Merge(environment, removed);
    }
}
