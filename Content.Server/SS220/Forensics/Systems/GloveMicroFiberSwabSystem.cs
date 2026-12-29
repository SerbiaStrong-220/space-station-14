// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Forensics.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Describes a physical sample produced by the glove-trace scanner.
/// </summary>
public sealed partial class GloveMicroFiberSwabSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GloveMicroFiberSwabComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// Finds the current swab in a scanner or analyzer, excluding swabs being deleted.
    /// </summary>
    public bool TryGetSwab(Entity<ItemSlotsComponent?> device, string slotId,
        out Entity<GloveMicroFiberSwabComponent> swab)
    {
        swab = default;
        if (!Resolve(device, ref device.Comp, false))
            return false;

        if (!_itemSlots.TryGetSlot(device, slotId, out var slot, device.Comp))
            return false;

        if (slot.Item == null || TerminatingOrDeleted(slot.Item.Value))
            return false;

        if (!TryComp<GloveMicroFiberSwabComponent>(slot.Item.Value, out var component))
            return false;

        swab = (slot.Item.Value, component);
        return true;
    }

    private void OnExamined(Entity<GloveMicroFiberSwabComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushText(Loc.GetString(ent.Comp.Used ? "glove-micro-fiber-swab-used" : "glove-micro-fiber-swab-unused"));
        if (!ent.Comp.Used)
            return;

        if (string.IsNullOrEmpty(ent.Comp.SourceName))
            return;

        args.PushText(Loc.GetString("glove-micro-fiber-swab-source",
            ("source", FormattedMessage.EscapeText(ent.Comp.SourceName))));
    }
}
