// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Akimbo.Systems;

using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SS220.Akimbo.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

public sealed partial class AkimboSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedActionsSystem _action = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<RequestShootEvent>(OnRequestShoot);

        SubscribeLocalEvent<AkimboComponent, EntGotInsertedIntoContainerMessage>(OnInsert);
        SubscribeLocalEvent<AkimboComponent, EntGotRemovedFromContainerMessage>(OnRemove);
        SubscribeLocalEvent<AkimboComponent, GunRefreshModifiersEvent>(OnGunRefresh);
        SubscribeLocalEvent<AkimboComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<AkimboOwnerComponent, AkimboToggleActionEvent>(OnAkimboAction);
        SubscribeLocalEvent<AkimboOwnerComponent, AkimboSkillAddedEvent>(OnSkillAdded);
        SubscribeLocalEvent<AkimboOwnerComponent, MapInitEvent>(OnOwnerMapInit);
        SubscribeLocalEvent<AkimboOwnerComponent, ComponentShutdown>(OnOwnerCompShutdown);

        SubscribeLocalEvent<IgnoreAkimboLevelComponent, ComponentInit>(OnIgnoreAkimboInit);
        SubscribeLocalEvent<IgnoreAkimboLevelComponent, ComponentShutdown>(OnIgnoreAkimboShutdown);
    }
    private void OnExamined(Entity<AkimboComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.RequiredLevel == null)
        {
            var noLevelLoc = Loc.GetString("akimbo-examined-no-level");
            args.PushMarkup(noLevelLoc, 100);
            return;
        }

        var loc = Loc.GetString("akimbo-examined", ("level", ent.Comp.RequiredLevel.Value));
        args.PushMarkup(loc, 100);
    }

    private void OnOwnerCompShutdown(Entity<AkimboOwnerComponent> ent, ref ComponentShutdown args)
    {
        _action.RemoveAction(ent.Owner, ent.Comp.AkimboActionEntity);
        RefreshAkimboModifiers(ent);
    }

    private void OnOwnerMapInit(Entity<AkimboOwnerComponent> ent, ref MapInitEvent args)
    {
        UpdateAction(ent);
        RefreshAkimboModifiers(ent);
    }

    private void OnSkillAdded(Entity<AkimboOwnerComponent> ent, ref AkimboSkillAddedEvent args)
    {
        UpdateAction(ent);
        RefreshAkimboModifiers(ent);
    }

    private void OnIgnoreAkimboShutdown(Entity<IgnoreAkimboLevelComponent> ent, ref ComponentShutdown args)
    {
        UpdateAction(ent);
        RefreshAkimboModifiers(ent);
    }

    private void OnIgnoreAkimboInit(Entity<IgnoreAkimboLevelComponent> ent, ref ComponentInit args)
    {
        UpdateAction(ent);
        RefreshAkimboModifiers(ent);
    }

    private void OnAkimboAction(Entity<AkimboOwnerComponent> ent, ref AkimboToggleActionEvent args)
    {
        if (args.Handled)
            return;

        ent.Comp.IsOn = !ent.Comp.IsOn;
        if (ent.Comp.AkimboActionEntity != null)
            _action.SetToggled(ent.Comp.AkimboActionEntity, ent.Comp.IsOn);

        args.Handled = true;
        RefreshAkimboModifiers(ent);
        Dirty(ent);
    }

    private void OnInsert(Entity<AkimboComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        UpdateAction(args.Container.Owner);
        RefreshAkimboModifiers(args.Container.Owner, ent);
    }

    private void OnRemove(Entity<AkimboComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        UpdateAction(args.Container.Owner);
        RefreshAkimboModifiers(args.Container.Owner, ent);
    }

    private void OnGunRefresh(Entity<AkimboComponent> ent, ref GunRefreshModifiersEvent args)
    {
        var user = Transform(ent.Owner).ParentUid;
        if (!Exists(user) || !HasComp<HandsComponent>(user) || !_hands.IsHolding(user, ent))
            return;

        if (!TryComp<AkimboOwnerComponent>(user, out var ownerComp))
            return;

        if (!ownerComp.IsOn)
            return;

        if (!MeetsSkillRequirement(ent, user))
            return;

        var guns = CountValidAkimboGunsInHands(user);

        if (guns < 2)
            return;

        args.MinAngle = (args.MinAngle + ent.Comp.MinAngle) * ent.Comp.SpreadMultiplier;
        args.MaxAngle = (args.MaxAngle + ent.Comp.MaxAngle) * ent.Comp.SpreadMultiplier;
        args.FireRate *= ent.Comp.FireRateMultiplier;
    }

    private void OnRequestShoot(RequestShootEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        if (!TryGetEntity(ev.Gun, out var gun))
            return;

        if (!TryComp<AkimboOwnerComponent>(user, out var ownerComp))
            return;

        if (!TryComp<AkimboComponent>(gun, out var mainAkimboComp))
            return;

        if (!ownerComp.IsOn)
            return;

        if (!_combatMode.IsInCombatMode(user))
            return;

        var hands = _hands.EnumerateHeld(user);
        var coords = GetCoordinates(ev.Coordinates);
        var target = GetEntity(ev.Target);

        foreach (var held in hands)
        {
            if (!TryComp<AkimboComponent>(held, out var heldAkimboComponent))
                continue;

            if (!TryComp<GunComponent>(held, out var gunComponent))
                continue;

            if (!MeetsSkillRequirement(heldAkimboComponent, user))
                continue;

            _gun.AttemptShoot(user, (held, gunComponent), coords, target);
        }
    }

    private bool MeetsSkillRequirement(AkimboComponent akimbo, EntityUid user)
    {
        if (akimbo.RequiredLevel == null)
            return true;

        if (!TryComp<AkimboOwnerComponent>(user, out var akimboOwner))
            return false;

        if (HasComp<IgnoreAkimboLevelComponent>(user))
            return true;

        return akimboOwner.Level >= akimbo.RequiredLevel.Value;
    }

    private int CountValidAkimboGunsInHands(EntityUid target)
    {
        if (!HasComp<HandsComponent>(target))
            return 0;

        int valid = 0;
        var hands = _hands.EnumerateHeld(target);
        foreach (var held in hands)
        {
            if (!HasComp<GunComponent>(held))
                continue;

            if (!TryComp<AkimboComponent>(held, out var akimbo))
                continue;

            if (!MeetsSkillRequirement(akimbo, target))
                continue;

            valid++;
        }

        return valid;
    }

    private void RefreshAkimboModifiers(EntityUid user, EntityUid? targetGun = null)
    {
        if (!HasComp<HandsComponent>(user))
            return;

        // in case if we want to update gun that not in the hands
        if (targetGun != null
         && HasComp<AkimboComponent>(targetGun.Value)
         && HasComp<GunComponent>(targetGun.Value)
         && !_hands.IsHolding(user, targetGun.Value))
            _gun.RefreshModifiers(targetGun.Value);

        var hands = _hands.EnumerateHeld(user);
        foreach (var held in hands)
        {
            if (!HasComp<AkimboComponent>(held))
                continue;

            if (HasComp<GunComponent>(held))
                _gun.RefreshModifiers(held);
        }
    }

    private void UpdateAction(EntityUid user)
    {
        if (_net.IsClient)
            return;

        if (!TryComp<AkimboOwnerComponent>(user, out var ownerComp))
            return;

        var guns = CountValidAkimboGunsInHands(user);

        if (guns >= 2)
            _action.AddAction(user, ref ownerComp.AkimboActionEntity, ownerComp.AkimboAction);

        else if (ownerComp.AkimboActionEntity != null)
            _action.RemoveAction(user, ownerComp.AkimboActionEntity);

        Dirty(user, ownerComp);
    }
}
