// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Forensics;
using Content.Server.SS220.Forensics.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.SS220.Forensics;
using Content.Shared.Toggleable;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Collects deposited material evidence or an item's own material reference into a new physical sample.
/// </summary>
public sealed partial class GloveMicroFiberScannerSystem : SharedGloveMicroFiberScannerSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private GloveMicroFiberSystem _gloveMicroFiber = default!;
    [Dependency] private GloveMicroFiberCapsuleSystem _capsules = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private StorageMicroFiberSystem _storageMicroFiber = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GloveMicroFiberScannerComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<GloveMicroFiberScannerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<GloveMicroFiberScannerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<GloveMicroFiberScannerComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<GloveMicroFiberScannerComponent, GetVerbsEvent<UtilityVerb>>(OnUtilityVerb);
        SubscribeLocalEvent<GloveMicroFiberScannerComponent, GloveMicroFiberScannerDoAfterEvent>(OnDoAfter);
    }

    private void OnInsertAttempt(Entity<GloveMicroFiberScannerComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (args.Cancelled || args.SlotEntity != ent.Owner || args.Slot.ID != ent.Comp.SampleSlot)
            return;

        if (!TryComp<GloveMicroFiberCapsuleComponent>(args.Item, out var capsule) || capsule.Used)
            args.Cancelled = true;
    }

    private void OnInserted(Entity<GloveMicroFiberScannerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        SetCapsulePrefix(ent, "loaded");
    }

    private void OnRemoved(Entity<GloveMicroFiberScannerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        CancelScan(ent);
        SetCapsulePrefix(ent, null);
    }

    private void SetCapsulePrefix(EntityUid scanner, string? prefix)
    {
        _item.SetHeldPrefix(scanner, prefix);
        _clothing.SetEquippedPrefix(scanner, prefix);
    }

    private void OnUnequipped(Entity<GloveMicroFiberScannerComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.ActiveScan?.Uid != args.User)
            return;

        CancelScan(ent);
    }

    private void CancelScan(Entity<GloveMicroFiberScannerComponent> ent)
    {
        var scan = ent.Comp.ActiveScan;
        if (scan == null)
            return;

        SetActiveScan(ent, null);
        if (DoAfter.IsRunning(scan))
            DoAfter.Cancel(scan);
    }

    private void SetActiveScan(Entity<GloveMicroFiberScannerComponent> ent, DoAfterId? scan)
    {
        ent.Comp.ActiveScan = scan;
        _appearance.SetData(ent, ToggleableVisuals.Enabled, scan != null);
    }

    private void OnUtilityVerb(Entity<GloveMicroFiberScannerComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;
        var target = args.Target;
        args.Verbs.Add(new UtilityVerb
        {
            Act = () => StartScan(ent, user, target),
            IconEntity = GetNetEntity(ent),
            Text = Loc.GetString("glove-micro-fiber-scanner-verb-text"),
            Message = Loc.GetString("glove-micro-fiber-scanner-verb-message"),
            DoContactInteraction = false,
        });
    }

    protected override void StartScan(Entity<GloveMicroFiberScannerComponent> ent, EntityUid user, EntityUid target)
    {
        if (DoAfter.IsRunning(ent.Comp.ActiveScan))
            return;

        if (!_capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out var capsule) || capsule.Comp.Used)
        {
            Popup.PopupEntity(Loc.GetString("glove-micro-fiber-scanner-load-capsule"), ent, user);
            return;
        }

        if (!CanScanTarget(ent, target))
        {
            Popup.PopupEntity(Loc.GetString("glove-micro-fiber-scanner-no-own-sample"), ent, user);
            return;
        }

        var doAfterEvent = new GloveMicroFiberScannerDoAfterEvent
        {
            Mode = ent.Comp.Mode,
            Capsule = GetNetEntity(capsule),
        };
        if (!DoAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.ScanDelay,
            doAfterEvent, ent, target: target, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DuplicateCondition = DuplicateConditions.SameTool,
            CancelDuplicate = false,
        }, out var id))
            return;

        if (DoAfter.IsRunning(id))
            SetActiveScan(ent, id);
    }

    private bool CanScanTarget(Entity<GloveMicroFiberScannerComponent> ent, EntityUid target)
    {
        if (ent.Comp.Mode != GloveMicroFiberScannerMode.OwnSample)
            return true;

        return HasOwnSample(target);
    }

    private bool HasOwnSample(EntityUid target)
    {
        if (_gloveMicroFiber.TryGetTrace(target, out _))
            return true;

        return _storageMicroFiber.TryGetTrace(target, out _);
    }

    private void OnDoAfter(Entity<GloveMicroFiberScannerComponent> ent, ref GloveMicroFiberScannerDoAfterEvent args)
    {
        if (ent.Comp.ActiveScan == args.DoAfter.Id)
            SetActiveScan(ent, null);

        if (args.Handled || args.Cancelled)
            return;

        if (args.Args.Target == null)
            return;

        var target = args.Args.Target.Value;
        if (Deleted(target))
            return;

        if (args.Mode != ent.Comp.Mode)
        {
            Popup.PopupEntity(Loc.GetString("glove-micro-fiber-scanner-mode-changed"), ent, args.User);
            return;
        }

        if (!_capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out var capsule))
            return;

        if (capsule.Comp.Used || GetNetEntity(capsule) != args.Capsule)
            return;

        if (!TryGetSample(target, args.Mode, out var traces, out var storageMicroFibers))
        {
            Popup.PopupEntity(Loc.GetString("glove-micro-fiber-scanner-no-own-sample"), ent, args.User);
            return;
        }

        if (!_itemSlots.TryEject(ent, ent.Comp.SampleSlot, args.User, out var item))
            return;

        capsule.Comp.GloveMicroFibers = traces;
        capsule.Comp.StorageMicroFibers = storageMicroFibers;
        capsule.Comp.Used = true;
        _appearance.SetData(capsule, ToggleableVisuals.Enabled, true);
        capsule.Comp.SourceName = Identity.Name(target, EntityManager);
        _metadata.SetEntityName(item.Value, Loc.GetString("glove-micro-fiber-capsule-label",
            ("source", capsule.Comp.SourceName)));
        Hands.PickupOrDrop(args.User, item.Value);
        args.Handled = true;
    }

    private bool TryGetSample(
        EntityUid target,
        GloveMicroFiberScannerMode mode,
        out List<GloveMicroFiberTrace> traces,
        out List<StorageMicroFiberTrace> storageMicroFibers)
    {
        if (mode == GloveMicroFiberScannerMode.SurfaceTraces)
        {
            CollectSurfaceTraces(target, out traces, out storageMicroFibers);
            return true;
        }

        traces = [];
        storageMicroFibers = [];
        if (_gloveMicroFiber.TryGetTrace(target, out var gloveTrace))
            traces = [gloveTrace];

        if (!_storageMicroFiber.TryGetTrace(target, out var fiber))
            return traces.Count != 0;

        storageMicroFibers = [fiber];
        return true;
    }

    private void CollectSurfaceTraces(
        EntityUid target,
        out List<GloveMicroFiberTrace> traces,
        out List<StorageMicroFiberTrace> storageMicroFibers)
    {
        traces = [];
        storageMicroFibers = [];
        if (!TryComp<ForensicsComponent>(target, out var forensics))
            return;

        traces = [.. forensics.GloveMicroFibers];
        storageMicroFibers = [.. forensics.StorageMicroFibers];
    }
}
