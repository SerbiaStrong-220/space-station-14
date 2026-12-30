// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Forensics.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Locates microfiber capsules in devices and describes their contents on examination.
/// </summary>
public sealed partial class GloveMicroFiberCapsuleSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GloveMicroFiberCapsuleComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// Finds the current capsule in a scanner or analyzer, excluding capsules being deleted.
    /// </summary>
    public bool TryGetCapsule(Entity<ItemSlotsComponent?> device, string slotId,
        out Entity<GloveMicroFiberCapsuleComponent> capsule)
    {
        capsule = default;
        if (!Resolve(device, ref device.Comp, false))
            return false;

        if (!_itemSlots.TryGetSlot(device, slotId, out var slot, device.Comp))
            return false;

        if (slot.Item == null || TerminatingOrDeleted(slot.Item.Value))
            return false;

        if (!TryComp<GloveMicroFiberCapsuleComponent>(slot.Item.Value, out var component))
            return false;

        capsule = (slot.Item.Value, component);
        return true;
    }

    private void OnExamined(Entity<GloveMicroFiberCapsuleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushText(Loc.GetString(ent.Comp.Used
            ? "glove-micro-fiber-capsule-used"
            : "glove-micro-fiber-capsule-unused"));
        if (!ent.Comp.Used)
            return;

        if (string.IsNullOrEmpty(ent.Comp.SourceName))
            return;

        args.PushText(Loc.GetString("glove-micro-fiber-capsule-source",
            ("source", FormattedMessage.EscapeText(ent.Comp.SourceName))));
    }
}
