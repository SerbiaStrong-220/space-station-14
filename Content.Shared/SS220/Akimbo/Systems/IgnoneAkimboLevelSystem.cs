// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.SS220.Akimbo.Components;

namespace Content.Shared.SS220.Akimbo.Systems;

public sealed partial class IgnoneAkimboLevelSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IgnoreAkimboLevelOnEquipComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<IgnoreAkimboLevelOnEquipComponent, GotUnequippedEvent>(OnGotUnequipped);
    }

    private void OnGotUnequipped(Entity<IgnoreAkimboLevelOnEquipComponent> ent, ref GotUnequippedEvent args)
    {
        bool otherSource = false;

        var slots = _inventory.GetSlotEnumerator(args.EquipTarget);

        while (slots.NextItem(out var item))
        {
            if (item == ent.Owner)
                continue;

            if (HasComp<IgnoreAkimboLevelOnEquipComponent>(item))
            {
                otherSource = true;
                break;
            }
        }

        if (!otherSource)
            RemComp<IgnoreAkimboLevelComponent>(args.EquipTarget);

    }

    private void OnGotEquipped(Entity<IgnoreAkimboLevelOnEquipComponent> ent, ref GotEquippedEvent args)
    {
        if (!TryComp<ClothingComponent>(ent, out var clothing))
            return;

        if ((args.SlotFlags & clothing.Slots) == SlotFlags.NONE)
            return;

        EnsureComp<IgnoreAkimboLevelComponent>(args.EquipTarget);
    }
}
