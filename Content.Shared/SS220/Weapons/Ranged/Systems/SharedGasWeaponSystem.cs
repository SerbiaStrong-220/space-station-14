// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.ActionBlocker;
using Content.Shared.Atmos.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.SS220.Weapons.Ranged.Components;
using Content.Shared.SS220.DnaLock;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Weapons.Ranged.Systems;

public abstract partial class SharedGasWeaponSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private DnaLockSystem _dnaLock = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GasWeaponComponent, ShotAttemptedEvent>(OnShootAttempt);
        SubscribeLocalEvent<GasWeaponComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<GasWeaponComponent, GetVerbsEvent<AlternativeVerb>>(OnGasWeaponAltVerb);
        SubscribeLocalEvent<GasWeaponComponent, GasWeaponFlushTankDoAfterEvent>(OnFlushDoAfter);
    }

    private void OnExamined(Entity<GasWeaponComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("gas-gun-examine",
            ("stateText", Loc.GetString(ent.Comp.GasStatus switch
            {
                GasWeaponGasStatus.Ready => "gas-gun-examine-ready",
                GasWeaponGasStatus.Contaminated => "gas-gun-examine-contaminated",
                _ => "gas-gun-examine-unready",
            }))));
    }

    protected virtual void OnShootAttempt(Entity<GasWeaponComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || ent.Comp.AvailableShots > 0)
            return;

        args.Cancel();
        // The server provides the sole authoritative feedback, including stale client budgets.
    }

    /// <summary>
    /// Caps this game's ammo request to the available gas budget.
    /// Non-gas items keep their original request unchanged.
    /// </summary>
    public int LimitShots(EntityUid uid, int requested)
    {
        if (!TryComp<GasWeaponComponent>(uid, out var comp))
            return requested;

        return Math.Min(requested, GetAvailableShots((uid, comp)));
    }

    protected virtual int GetAvailableShots(Entity<GasWeaponComponent> ent)
    {
        return ent.Comp.AvailableShots;
    }

    protected Entity<GasTankComponent>? GetGas(Entity<GasWeaponComponent> ent)
    {
        if (ent.Comp.InternalTank)
            return TryComp<GasTankComponent>(ent, out var internalTank) ? (ent.Owner, internalTank) : null;

        if (!_container.TryGetContainer(ent.Owner, ent.Comp.TankSlotId, out var container) ||
            container is not ContainerSlot { ContainedEntity: { } contained } ||
            !TryComp<GasTankComponent>(contained, out var tank))
            return null;

        return (contained, tank);
    }

    private void OnGasWeaponAltVerb(Entity<GasWeaponComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !args.CanComplexInteract ||
            !ent.Comp.InternalTank || GetGas(ent) == null)
            return;

        var user = args.User;
        if (!_dnaLock.CanUseInterface(ent, user))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("gas-gun-flush-tank"),
            Impact = LogImpact.Low,
            Act = () => StartFlush(ent, user),
        });
    }

    private void StartFlush(Entity<GasWeaponComponent> ent, EntityUid user)
    {
        if (TerminatingOrDeleted(ent) || !_actionBlocker.CanComplexInteract(user) ||
            !_actionBlocker.CanInteract(user, ent) || !_interaction.InRangeUnobstructed(user, ent.Owner) ||
            !ent.Comp.InternalTank || GetGas(ent) == null)
            return;

        if (!_dnaLock.CanUseInterface(ent, user))
            return;

        var doAfterArgs = new DoAfterArgs(EntityManager,
            user,
            ent.Comp.FlushTime,
            new GasWeaponFlushTankDoAfterEvent(),
            eventTarget: ent,
            target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnFlushDoAfter(Entity<GasWeaponComponent> ent, ref GasWeaponFlushTankDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !ent.Comp.InternalTank ||
            !_actionBlocker.CanComplexInteract(args.User) ||
            !_actionBlocker.CanInteract(args.User, ent) ||
            !_interaction.InRangeUnobstructed(args.User, ent.Owner) ||
            GetGas(ent) is not { } tank)
            return;

        if (!_dnaLock.CanUseInterface(ent, args.User))
            return;

        args.Handled = true;
        ReleaseGas(ent, tank);
    }

    protected virtual void ReleaseGas(Entity<GasWeaponComponent> ent, Entity<GasTankComponent> tank)
    {
    }
}

[Serializable, NetSerializable]
public sealed partial class GasWeaponFlushTankDoAfterEvent : SimpleDoAfterEvent;
