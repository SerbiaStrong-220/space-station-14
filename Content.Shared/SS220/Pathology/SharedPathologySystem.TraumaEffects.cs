// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SS220.ChangeSpeedDoAfters.Events;
using Content.Shared.SS220.Surgery;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Pathology;

public abstract partial class SharedPathologySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private void InitializeTraumaEffectsEvents()
    {
        SubscribeLocalEvent<PathologyHolderComponent, BeforeDoAfterStartEvent>(OnBeforeDoAfterStart);
        SubscribeLocalEvent<PathologyHolderComponent, PathologyRemovedEvent>(OnPathologyRemoved);

        // equipping is handled on the holder, the gun component and hand events pair belongs to upstream
        SubscribeLocalEvent<PathologyHolderComponent, DidEquipHandEvent>(OnHolderEquippedHand);
        SubscribeLocalEvent<PathologyHolderComponent, DidUnequipHandEvent>(OnHolderUnequippedHand);
        SubscribeLocalEvent<GunComponent, ItemWieldedEvent>(OnGunWielded);
        SubscribeLocalEvent<GunComponent, ItemUnwieldedEvent>(OnGunUnwielded);
        SubscribeLocalEvent<GunComponent, GunRefreshModifiersEvent>(OnGunRefreshModifiers, after: [typeof(BatteryWeaponFireModesSystem)]);
    }

    private void OnBeforeDoAfterStart(Entity<PathologyHolderComponent> ent, ref BeforeDoAfterStartEvent args)
    {
        if (args.Args.ArgFlags.HasFlag(DoAfterArgFlags.IgnoreTraitsModification))
            return;

        var actingHand = GetActingHand(ent.Owner, args.Args.Used);
        var totalModifier = 1f;
        foreach (var (protoId, data) in ent.Comp.ActivePathologies)
        {
            if (!TryResolveDefinition(protoId, data.Level, out var proto, out var definition))
                continue;

            // a trauma of one arm slows only the actions of that hand
            if (actingHand is { } acting &&
                proto.TargetZone is { } zone &&
                TryResolveHandLocation(zone, out var traumaHand) &&
                traumaHand != acting)
            {
                continue;
            }

            totalModifier *= definition.DoAfterDelayModifier;
        }

        args.Args.DelayModifier *= totalModifier;
    }

    /// <summary>
    /// The hand holding the used item, otherwise the active one.
    /// Null when both hands act (a wielded item) or the hand has no side, then traumas of both arms count.
    /// </summary>
    private HandLocation? GetActingHand(EntityUid user, EntityUid? used)
    {
        if (!TryComp<HandsComponent>(user, out var hands))
            return null;

        if (TryComp<WieldableComponent>(used, out var wield) && wield.Wielded)
            return null;

        var handId = _hands.IsHolding((user, hands), used, out var inHand) ? inHand : hands.ActiveHandId;
        if (!_hands.TryGetHand((user, hands), handId, out var hand) || hand.Value.Location == HandLocation.Middle)
            return null;

        return hand.Value.Location;
    }

    private void HandleTraumaSeverityChanged(Entity<PathologyHolderComponent> ent, ref PathologySeverityChanged args)
    {
        RefreshHeldGuns(ent.Owner);
    }

    private void OnPathologyRemoved(Entity<PathologyHolderComponent> ent, ref PathologyRemovedEvent args)
    {
        RefreshHeldGuns(ent.Owner);
        _blindable.UpdateIsBlind(ent.Owner);
    }

    private void OnHolderEquippedHand(Entity<PathologyHolderComponent> ent, ref DidEquipHandEvent args)
    {
        if (TryComp<GunComponent>(args.Equipped, out var gun))
            _gun.RefreshModifiers((args.Equipped, gun));
    }

    private void OnHolderUnequippedHand(Entity<PathologyHolderComponent> ent, ref DidUnequipHandEvent args)
    {
        if (TryComp<GunComponent>(args.Unequipped, out var gun))
            _gun.RefreshModifiers((args.Unequipped, gun));
    }

    private void OnGunWielded(Entity<GunComponent> ent, ref ItemWieldedEvent args)
    {
        _gun.RefreshModifiers((ent.Owner, ent.Comp));
    }

    private void OnGunUnwielded(Entity<GunComponent> ent, ref ItemUnwieldedEvent args)
    {
        _gun.RefreshModifiers((ent.Owner, ent.Comp));
    }

    private void OnGunRefreshModifiers(Entity<GunComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (!_container.TryGetContainingContainer((ent.Owner, null), out var container))
            return;

        if (!TryComp<HandsComponent>(container.Owner, out var hands) ||
            !_hands.TryGetHand((container.Owner, hands), container.ID, out var heldHand))
        {
            return;
        }

        if (!TryComp<PathologyHolderComponent>(container.Owner, out var holder))
            return;

        var isWielded = TryComp<WieldableComponent>(ent.Owner, out var wield) && wield.Wielded;
        var modifier = GetGunSpreadModifier(holder, heldHand.Value.Location, isWielded);

        if (modifier <= 1f)
            return;

        args.MinAngle = new Angle(args.MinAngle.Theta * modifier);
        args.MaxAngle = new Angle(args.MaxAngle.Theta * modifier);
    }

    private float GetGunSpreadModifier(PathologyHolderComponent holder, HandLocation heldLocation, bool isWielded)
    {
        var maxModifier = 1f;

        foreach (var (protoId, data) in holder.ActivePathologies)
        {
            if (!TryResolveDefinition(protoId, data.Level, out var proto, out var definition))
                continue;

            if (definition.GunSpreadModifier <= 1f ||
                proto.TargetZone is not { } zone ||
                !TryResolveHandLocation(zone, out var traumaHand))
            {
                continue;
            }

            if (!isWielded && traumaHand != heldLocation)
                continue;

            if (definition.GunSpreadModifier > maxModifier)
                maxModifier = definition.GunSpreadModifier;
        }

        return maxModifier;
    }

    protected void RefreshHeldGuns(EntityUid holderUid)
    {
        if (!TryComp<HandsComponent>(holderUid, out var hands))
            return;

        foreach (var held in _hands.EnumerateHeld((holderUid, hands)))
        {
            if (TryComp<GunComponent>(held, out var gun))
                _gun.RefreshModifiers((held, gun));
        }
    }

    protected bool TryResolveDefinition(
        ProtoId<PathologyPrototype> protoId,
        int level,
        out PathologyPrototype proto,
        out PathologyDefinition definition)
    {
        definition = default!;
        if (!_prototype.Resolve(protoId, out proto!))
            return false;

        if (level < 0 || level >= proto.Definition.Length)
            return false;

        definition = proto.Definition[level];
        return true;
    }

    private static bool TryResolveHandLocation(SurgeryPuppetPart zone, out HandLocation location)
    {
        switch (zone)
        {
            case SurgeryPuppetPart.LeftArm:
            case SurgeryPuppetPart.LeftHand:
                location = HandLocation.Left;
                return true;
            case SurgeryPuppetPart.RightArm:
            case SurgeryPuppetPart.RightHand:
                location = HandLocation.Right;
                return true;
            default:
                location = default;
                return false;
        }
    }
}
