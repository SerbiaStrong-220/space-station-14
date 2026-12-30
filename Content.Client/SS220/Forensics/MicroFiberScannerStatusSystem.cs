// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Items;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.SS220.Forensics;
using Content.Shared.Toggleable;

namespace Content.Client.SS220.Forensics;

/// <summary>
/// Adds the selected collection mode to the held scanner's HUD.
/// </summary>
public sealed partial class MicroFiberScannerStatusSystem : SharedMicroFiberScannerSystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    protected override bool CanInsertCapsule(EntityUid item)
    {
        if (!TryComp<AppearanceComponent>(item, out var appearance))
            return false;

        return !_appearance.TryGetData(item, ToggleableVisuals.Enabled, out bool used, appearance) || !used;
    }

    public override void Initialize()
    {
        base.Initialize();

        Subs.ItemStatus<MicroFiberScannerComponent>(ent =>
        {
            if (!_itemSlots.TryGetSlot(ent, ent.Comp.SampleSlot, out var slot))
                return null;

            return new MicroFiberScannerStatusControl(ent, slot);
        });
    }
}
