using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;

namespace Content.Shared.Hands.EntitySystems;

public sealed partial class ExtraHandsEquipmentSystem : EntitySystem //SS220-zombie-infection-diagnosis
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!; //SS220-zombie-infection-diagnosis

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ExtraHandsEquipmentComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<ExtraHandsEquipmentComponent, GotUnequippedEvent>(OnUnequipped);
    }

    private void OnEquipped(Entity<ExtraHandsEquipmentComponent> ent, ref GotEquippedEvent args)
    {
        if (!TryComp<HandsComponent>(args.EquipTarget, out var handsComp))
            return;

        AddEquipmentHands(ent, (args.EquipTarget, handsComp)); //SS220-zombie-infection-diagnosis
    }

    //SS220-zombie-infection-diagnosis begin
    /// <summary>
    /// Rebuilds extra hands only from equipment the character is actually wearing now.
    /// </summary>
    public void RestoreEquippedHands(EntityUid patient)
    {
        if (!TryComp<HandsComponent>(patient, out var hands))
            return;

        var slots = _inventory.GetSlotEnumerator(patient);
        while (slots.NextItem(out var item))
        {
            if (TryComp<ExtraHandsEquipmentComponent>(item, out var equipment))
                AddEquipmentHands((item, equipment), (patient, hands));
        }
    }

    private void AddEquipmentHands(Entity<ExtraHandsEquipmentComponent> equipment, Entity<HandsComponent?> hands)
    {
        foreach (var (handName, hand) in equipment.Comp.Hands)
        {
            // Include the equipment identity so several different items can grant the same hand name.
            var handId = $"{GetNetEntity(equipment.Owner).Id}-{handName}";
            _hands.AddHand(hands, handId, hand.Location);
        }
    }
    //SS220-zombie-infection-diagnosis end

    private void OnUnequipped(Entity<ExtraHandsEquipmentComponent> ent, ref GotUnequippedEvent args)
    {
        if (!TryComp<HandsComponent>(args.EquipTarget, out var handsComp))
            return;

        foreach (var handName in ent.Comp.Hands.Keys)
        {
            // add the NetEntity id to the container name to prevent multiple items with this component from conflicting
            var handId = $"{GetNetEntity(ent.Owner).Id}-{handName}";
            _hands.RemoveHand((args.EquipTarget, handsComp), handId);
        }
    }
}
