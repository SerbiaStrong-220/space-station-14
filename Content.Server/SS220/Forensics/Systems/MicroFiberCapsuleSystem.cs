// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.GameTicking;
using Content.Server.SS220.Forensics.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.SS220.Forensics;
using Content.Shared.SS220.HiddenDescription;
using Content.Shared.Toggleable;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Manages reusable capsules, their evidence and the visible state shared with clients.
/// </summary>
public sealed partial class MicroFiberCapsuleSystem : EntitySystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MicroFiberCapsuleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MicroFiberCapsuleComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// Finds the current capsule in a scanner or analyzer, excluding capsules being deleted.
    /// </summary>
    public bool TryGetCapsule(Entity<ItemSlotsComponent?> device, string slotId,
        out Entity<MicroFiberCapsuleComponent> capsule, bool requireUnlocked = false)
    {
        capsule = default;
        if (!Resolve(device, ref device.Comp, false))
            return false;

        if (!_itemSlots.TryGetSlot(device, slotId, out var slot, device.Comp))
            return false;

        if (requireUnlocked && slot.Locked)
            return false;

        if (slot.Item == null || TerminatingOrDeleted(slot.Item.Value))
            return false;

        if (!TryComp<MicroFiberCapsuleComponent>(slot.Item.Value, out var component))
            return false;

        capsule = (slot.Item.Value, component);
        return true;
    }

    private void OnMapInit(Entity<MicroFiberCapsuleComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Used)
            _appearance.SetData(ent, ToggleableVisuals.Enabled, true);
    }

    /// <summary>
    /// Generates a permanent material code only if the source has none yet.
    /// </summary>
    public string EnsureSourceCode(ref string? code)
    {
        if (code != null)
            return code;

        var bytes = new byte[MicroFiberAnalyzerUi.SourceCodeByteCount];
        _random.NextBytes(bytes);
        code = Convert.ToHexString(bytes);
        return code;
    }

    /// <summary>
    /// Captures the public name and appearance shared by capsule labels, analysis history and printed reports.
    /// </summary>
    public (string Name, EntProtoId? Prototype) GetSourceAppearance(EntityUid source)
    {
        // Hidden names are applied to metadata on the client. A shared sample has no individual viewer.
        if (TryComp<HiddenDescriptionComponent>(source, out var hidden) &&
            hidden.HiddenName != null && hidden.NameEntries.Count > 0)
            return (Loc.GetString(hidden.HiddenName), null);

        var name = Identity.Name(source, EntityManager);
        if (TryComp<ChameleonClothingComponent>(source, out var chameleon) && chameleon.Default != null)
            return (name, chameleon.Default);

        return (name, MetaData(source).EntityPrototype?.ID);
    }

    /// <summary>
    /// Stores the scanner's snapshot in an empty capsule and updates its public label and fill indicator.
    /// </summary>
    public bool TryFill(Entity<MicroFiberCapsuleComponent?> ent, EntityUid target, MicroFiberScannerMode mode,
        List<GloveMicroFiberTrace> gloves, List<StorageMicroFiberTrace> storage)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (ent.Comp.Used)
            return false;

        ent.Comp.Mode = mode;
        ent.Comp.CollectedAt = _gameTicker.RoundDuration();
        ent.Comp.GloveMicroFibers = gloves;
        ent.Comp.StorageMicroFibers = storage;
        ent.Comp.SourceName = GetSourceAppearance(target).Name;
        ent.Comp.Used = true;
        _appearance.SetData(ent, ToggleableVisuals.Enabled, true);
        _metadata.SetEntityName(ent, Loc.GetString("micro-fiber-capsule-label",
            ("source", ent.Comp.SourceName)));
        return true;
    }

    /// <summary>
    /// Clears the evidence on the capsule, leaving the analyzer's archived copy intact.
    /// </summary>
    public void Clear(Entity<MicroFiberCapsuleComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.GloveMicroFibers.Clear();
        ent.Comp.StorageMicroFibers.Clear();
        ent.Comp.SourceName = string.Empty;
        ent.Comp.Mode = default;
        ent.Comp.CollectedAt = TimeSpan.Zero;
        ent.Comp.Used = false;
        _appearance.SetData(ent, ToggleableVisuals.Enabled, false);
        var prototype = MetaData(ent).EntityPrototype;
        if (prototype != null)
            _metadata.SetEntityName(ent, prototype.Name);
    }

    private void OnExamined(Entity<MicroFiberCapsuleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushText(Loc.GetString(ent.Comp.Used
            ? "micro-fiber-capsule-used"
            : "micro-fiber-capsule-unused"));
        if (!ent.Comp.Used)
            return;

        args.PushText(MicroFiberAnalyzerUi.FormatCollection(ent.Comp.Mode, ent.Comp.CollectedAt));
        if (string.IsNullOrEmpty(ent.Comp.SourceName))
            return;

        args.PushText(Loc.GetString("micro-fiber-capsule-source",
            ("source", ent.Comp.SourceName)));
    }
}
