// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.SS220.IgnoreWield;
using Robust.Shared.Containers;
using Content.Server.Weapons.Ranged.Systems;
using Content.Server.Hands.Systems;

namespace Content.Server.SS220.IgnoreWield;

public sealed partial class IgnoreWieldSystem : EntitySystem
{
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IgnoreWieldOnEquipComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<IgnoreWieldOnEquipComponent, GotUnequippedEvent>(OnUnequipped);

        SubscribeLocalEvent<IgnoreWieldComponent, ComponentRemove>(OnCompRemove);
        SubscribeLocalEvent<IgnoreWieldComponent, ComponentInit>(OnCompInit);

        SubscribeLocalEvent<GunWieldBonusComponent, EntGotInsertedIntoContainerMessage>(OnEntGotInsertedIntoContainer);
        SubscribeLocalEvent<GunWieldBonusComponent, EntGotRemovedFromContainerMessage>(OnEntGotRemovedFromContainer);
    }

    private void OnEntGotInsertedIntoContainer(Entity<GunWieldBonusComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (HasComp<GunComponent>(ent))
            _gun.RefreshModifiers(ent.Owner);
    }

    private void OnEntGotRemovedFromContainer(Entity<GunWieldBonusComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (HasComp<GunComponent>(ent))
            _gun.RefreshModifiers(ent.Owner);
    }

    private void OnCompInit(Entity<IgnoreWieldComponent> ent, ref ComponentInit args)
    {
        RefreshWieldModifiers(ent);
    }

    private void OnCompRemove(Entity<IgnoreWieldComponent> ent, ref ComponentRemove args)
    {
        RefreshWieldModifiers(ent);
    }

    private void OnUnequipped(Entity<IgnoreWieldOnEquipComponent> ent, ref GotUnequippedEvent args)
    {
        RefreshIgnoreWield(args.EquipTarget);
    }

    private void OnEquipped(Entity<IgnoreWieldOnEquipComponent> ent, ref GotEquippedEvent args)
    {
        RefreshIgnoreWield(args.EquipTarget);
    }

    private void RefreshWieldModifiers(EntityUid entity)
    {
        var held = _hands.EnumerateHeld(entity);

        foreach (var item in held)
        {
            if (HasComp<GunWieldBonusComponent>(item))
                _gun.RefreshModifiers(item);
        }
    }

    private void RefreshIgnoreWield(EntityUid target)
    {
        var slots = _inventory.GetSlotEnumerator(target);
        var aggregate = false;
        var anySource = false;

        while (slots.NextItem(out var worn))
        {
            if (!TryComp<IgnoreWieldOnEquipComponent>(worn, out var otherWieldComp))
                continue;

            if (!TryComp<ClothingComponent>(worn, out var otherClothingComp))
                continue;

            if (!_inventory.TryGetContainingSlot(worn, out var slot))
                continue;

            if ((otherClothingComp.Slots & slot.SlotFlags) == SlotFlags.NONE)
                continue;

            anySource = true;
            aggregate |= otherWieldComp.IgnoreWeaponStats;
        }

        if (!anySource)
        {
            RemComp<IgnoreWieldComponent>(target);
            return;
        }

        var comp = EnsureComp<IgnoreWieldComponent>(target);
        if (comp.IgnoreWeaponStats == aggregate)
            return;

        comp.IgnoreWeaponStats = aggregate;
        RefreshWieldModifiers(target);
    }
}
