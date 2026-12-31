// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Forensics;
using Content.Server.SS220.Forensics.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.SS220.Forensics;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Collects deposited material evidence or an item's own material reference into a new physical sample.
/// </summary>
public sealed partial class MicroFiberScannerSystem : SharedMicroFiberScannerSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private GloveMicroFiberSystem _gloveMicroFiber = default!;
    [Dependency] private MicroFiberCapsuleSystem _capsules = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private StorageMicroFiberSystem _storageMicroFiber = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MicroFiberScannerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<DoAfterComponent, ComponentRemove>(OnDoAfterRemove);
        SubscribeLocalEvent<MicroFiberScannerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<MicroFiberScannerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<MicroFiberScannerComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<MicroFiberScannerComponent, GetVerbsEvent<UtilityVerb>>(OnUtilityVerb);
        SubscribeLocalEvent<MicroFiberScannerComponent, MicroFiberScannerDoAfterEvent>(OnDoAfter);
    }

    protected override bool CanInsertCapsule(EntityUid item)
    {
        return TryComp<MicroFiberCapsuleComponent>(item, out var capsule) && !capsule.Used;
    }

    private void OnShutdown(Entity<MicroFiberScannerComponent> ent, ref ComponentShutdown args)
    {
        CancelScan(ent);
    }

    private void OnDoAfterRemove(Entity<DoAfterComponent> ent, ref ComponentRemove args)
    {
        // Removing the user's DoAfterComponent does not raise cancellation events.
        foreach (var action in ent.Comp.DoAfters.Values)
        {
            if (action.Args.Event is not MicroFiberScannerDoAfterEvent)
                continue;

            if (action.Args.EventTarget == null)
                continue;

            var scanner = action.Args.EventTarget.Value;
            if (!TryComp<MicroFiberScannerComponent>(scanner, out var component))
                continue;

            if (component.ActiveScan != action.Id)
                continue;

            SetActiveScan((scanner, component), null);
        }
    }

    private void OnInserted(Entity<MicroFiberScannerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        SetCapsulePrefix(ent, "loaded");
    }

    private void OnRemoved(Entity<MicroFiberScannerComponent> ent, ref EntRemovedFromContainerMessage args)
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

    private void OnUnequipped(Entity<MicroFiberScannerComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.ActiveScan?.Uid != args.User)
            return;

        CancelScan(ent);
    }

    private void CancelScan(Entity<MicroFiberScannerComponent> ent)
    {
        var scan = ent.Comp.ActiveScan;
        if (scan == null)
            return;

        SetActiveScan(ent, null);
        if (DoAfter.IsRunning(scan))
            DoAfter.Cancel(scan);
    }

    private void SetActiveScan(Entity<MicroFiberScannerComponent> ent, DoAfterId? scan)
    {
        ent.Comp.ActiveScan = scan;
        ent.Comp.ScanStream = scan == null
            ? _audio.Stop(ent.Comp.ScanStream)
            : _audio.PlayPvs(ent.Comp.SoundScan, ent)?.Entity;
    }

    private void OnUtilityVerb(Entity<MicroFiberScannerComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;
        var target = args.Target;
        args.Verbs.Add(new UtilityVerb
        {
            Act = () => StartScan(ent, user, target),
            IconEntity = GetNetEntity(ent),
            Text = Loc.GetString("micro-fiber-scanner-verb-text"),
            Message = Loc.GetString("micro-fiber-scanner-verb-message"),
            DoContactInteraction = false,
        });
    }

    protected override void StartScan(Entity<MicroFiberScannerComponent> ent, EntityUid user, EntityUid target)
    {
        if (DoAfter.IsRunning(ent.Comp.ActiveScan))
            return;

        if (!_capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out var capsule) || capsule.Comp.Used)
        {
            Popup.PopupEntity(Loc.GetString("micro-fiber-scanner-load-capsule"), ent, user);
            return;
        }

        if (!CanScanTarget(ent, target))
        {
            Popup.PopupEntity(Loc.GetString("micro-fiber-scanner-no-own-sample"), ent, user);
            return;
        }

        var doAfterEvent = new MicroFiberScannerDoAfterEvent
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

    private bool CanScanTarget(Entity<MicroFiberScannerComponent> ent, EntityUid target)
    {
        if (ent.Comp.Mode != MicroFiberScannerMode.OwnSample)
            return true;

        return HasOwnSample(target);
    }

    private bool HasOwnSample(EntityUid target)
    {
        if (_gloveMicroFiber.TryGetTrace(target, out _))
            return true;

        return _storageMicroFiber.TryGetTrace(target, out _);
    }

    private void OnDoAfter(Entity<MicroFiberScannerComponent> ent, ref MicroFiberScannerDoAfterEvent args)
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
            Popup.PopupEntity(Loc.GetString("micro-fiber-scanner-mode-changed"), ent, args.User);
            return;
        }

        if (!_capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out var capsule))
            return;

        if (capsule.Comp.Used || GetNetEntity(capsule) != args.Capsule)
            return;

        if (!TryGetSample(target, args.Mode, out var traces, out var storageMicroFibers))
        {
            Popup.PopupEntity(Loc.GetString("micro-fiber-scanner-no-own-sample"), ent, args.User);
            return;
        }

        if (!_itemSlots.TryEject(ent, ent.Comp.SampleSlot, args.User, out var item))
            return;

        if (!_capsules.TryFill((capsule.Owner, capsule.Comp), target, args.Mode, traces, storageMicroFibers))
            return;

        Hands.PickupOrDrop(args.User, item.Value);
        args.Handled = true;
    }

    private bool TryGetSample(
        EntityUid target,
        MicroFiberScannerMode mode,
        out List<GloveMicroFiberTrace> traces,
        out List<StorageMicroFiberTrace> storageMicroFibers)
    {
        if (mode == MicroFiberScannerMode.SurfaceTraces)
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
        storageMicroFibers = [.. forensics.StorageMicroFibers.Values];
    }
}
