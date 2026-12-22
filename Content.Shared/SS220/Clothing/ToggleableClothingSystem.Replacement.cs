// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.SS220.Clothing;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Clothing.EntitySystems;

public sealed partial class ToggleableClothingSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly ProtoId<TagPrototype>[] SuitTags = ["Hardsuit", "PressureProtectionSuit", "SuitEVA", "HelmetEVA"];

    private void InitializeReplacement()
    {
        SubscribeLocalEvent<ToggleableClothingReplacementComponent, ComponentInit>(OnReplacementInit);
        SubscribeLocalEvent<ToggleableClothingReplacementComponent, EntityTerminatingEvent>(OnCarrierTerminating);
        SubscribeLocalEvent<ToggleableClothingReplacementComponent, ComponentShutdown>(OnReplacementShutdown);
        SubscribeLocalEvent<ToggleableClothingComponent, ComponentShutdown>(OnToggleableShutdown);
    }

    private void OnReplacementInit(Entity<ToggleableClothingReplacementComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Storage = _containerSystem.EnsureContainer<ContainerSlot>(ent, "toggleable-clothing-replaced");
    }

    private void OnCarrierTerminating(Entity<ToggleableClothingReplacementComponent> ent, ref EntityTerminatingEvent args)
    {
        // Preserve the garment when only the carrier is destroyed, not when deleting the whole inventory.
        if (!_timing.ApplyingState
            && !TerminatingOrDeleted(Transform(ent).ParentUid)
            && ent.Comp.Storage.ContainedEntity is { } stored)
            _transform.AttachToGridOrMap(stored);
    }

    private void OnReplacementShutdown(Entity<ToggleableClothingReplacementComponent> ent, ref ComponentShutdown args)
    {
        if (!_timing.ApplyingState && !TerminatingOrDeleted(ent) && ent.Comp.Storage.ContainedEntity is { } stored)
            _transform.DropNextTo(stored, ent.Owner);
    }

    private void OnToggleableShutdown(Entity<ToggleableClothingComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<ToggleableClothingReplacementComponent>(ent, out var replacement))
            OnReplacementShutdown((ent.Owner, replacement), ref args);
    }

    private bool HandleReplacement(
        Entity<ToggleableClothingComponent> carrier,
        EntityUid wearer,
        EntityUid original)
    {
        if (!TryComp<ToggleableClothingReplacementComponent>(carrier, out var replacement)
            || replacement.Storage.ContainedEntity != null
            || toggleable.ClothingUid is not { } attached
            || !_inventorySystem.InSlotWithFlags(carrier, toggleable.RequiredFlags)
            || !_inventorySystem.TryGetSlotContainer(wearer, toggleable.Slot, out var container, out var slot)
            || slot.SlotFlags is not (SlotFlags.OUTERCLOTHING or SlotFlags.HEAD))
            return false;

        // Fleeting clothing is destroyed on removal and cannot be returned.
        if (HasComp<FleetingClothingComponent>(original) || IsSuitEquipment(original, slot.SlotFlags))
            return false;

        if (TryComp<ClothingComponent>(original, out var clothing)
            && (clothing.EquipDelay > TimeSpan.Zero || clothing.UnequipDelay > TimeSpan.Zero))
            return false;

        // Check the DNA lock before moving the original garment.
        if (!_inventorySystem.CanEquip(wearer, attached, slot.Name, out var reason, slot)
            || !_inventorySystem.CanUnequip(wearer, slot.Name, out reason, container, slot))
        {
            _popupSystem.PopupClient(Loc.GetString(reason), wearer, wearer);
            return true;
        }

        // Moving directly between containers keeps suit storage equipped, including connected tanks.
        RaiseLocalEvent(original, new BeforeGettingUnequippedEvent(wearer, wearer, original, slot));
        RaiseLocalEvent(wearer, new BeforeUnequipEvent(wearer, wearer, original, slot));
        if (container.ContainedEntity != original || !_containerSystem.Insert(original, replacement.Storage))
            return false;

        if (!_inventorySystem.TryEquip(wearer, attached, slot.Name, triggerHandContact: true))
            RestoreItem(wearer, original, slot.Name);

        if (slot.SlotFlags == SlotFlags.OUTERCLOTHING)
            CheckSuitStorage(wearer);

        return true;
    }

    private bool IsSuitEquipment(EntityUid item, SlotFlags slot)
    {
        if (HasComp<AttachedClothingComponent>(item) || _tags.HasAnyTag(item, SuitTags))
            return true;

        if (slot == SlotFlags.HEAD)
            return HasComp<BreathToolComponent>(item);

        if (TryComp<ToggleableClothingComponent>(item, out var suit) && HasComp<BreathToolComponent>(suit.ClothingUid))
            return true;

        // The untagged NTSRA voidsuit has no attached helmet but protects hands via the outer slot.
        return TryComp<DamageOnInteractProtectionComponent>(item, out var protection)
            && protection.Slots.HasFlag(SlotFlags.OUTERCLOTHING);
    }

    private bool TryRetract(
        ToggleableClothingComponent toggleable,
        EntityUid user,
        EntityUid wearer,
        bool triggerHandContact = false)
    {
        // Never force-remove another item if the attached piece is already gone.
        return _inventorySystem.TryGetSlotEntity(wearer, toggleable.Slot, out var equipped)
            && equipped == toggleable.ClothingUid
            && _inventorySystem.TryUnequip(user, wearer, toggleable.Slot, force: true, triggerHandContact: triggerHandContact);
    }

    private void RestoreReplacement(EntityUid carrier, GotUnequippedEvent args)
    {
        if (TerminatingOrDeleted(args.EquipTarget)
            || !TryComp<ToggleableClothingReplacementComponent>(carrier, out var replacement))
            return;

        if (replacement.Storage.ContainedEntity is { } stored)
            RestoreItem(args.EquipTarget, stored, args.Slot);

        if (args.SlotFlags == SlotFlags.OUTERCLOTHING)
            CheckSuitStorage(args.EquipTarget);
    }

    private void RestoreItem(EntityUid wearer, EntityUid item, string slot)
    {
        // CanEquip cannot reach the item inside the carrier's private container.
        _transform.DropNextTo(item, wearer);
        if (!_inventorySystem.TryGetSlotEntity(wearer, slot, out _)
            && _inventorySystem.TryEquip(wearer, item, slot, silent: true))
            return;

        PickupOrNotify(wearer, item);
        _movementSpeed.RefreshMovementSpeedModifiers(wearer);
    }

    private void CheckSuitStorage(EntityUid wearer)
    {
        const string slot = "suitstorage";
        if (!_inventorySystem.TryGetSlotEntity(wearer, slot, out var item))
            return;

        if (_inventorySystem.TryGetSlotEntity(wearer, "outerClothing", out var suit)
            && TryComp<AllowSuitStorageComponent>(suit, out var storage)
            && !_whitelist.IsWhitelistFailOrNull(storage.Whitelist, item.Value))
            return;

        if (_inventorySystem.TryUnequip(wearer, slot, out var removed, force: true))
            PickupOrNotify(wearer, removed.Value);
    }

    private void PickupOrNotify(EntityUid wearer, EntityUid item)
    {
        if (_hands.TryPickupAnyHand(wearer, item))
            return;

        if (_netMan.IsServer)
            _popupSystem.PopupEntity(Loc.GetString("inventory-component-dropped-from-unequip", ("items", 1)), wearer, wearer);
    }
