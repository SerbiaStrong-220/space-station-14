// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// Predicts the scanner's mode switch and displays its current collection mode.
/// </summary>
public abstract partial class SharedMicroFiberScannerSystem : EntitySystem
{
    [Dependency] protected SharedPopupSystem Popup = default!;
    [Dependency] protected SharedHandsSystem Hands = default!;
    [Dependency] protected SharedDoAfterSystem DoAfter = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MicroFiberScannerComponent, BeforeRangedInteractEvent>(OnBeforeRangedInteract);
        SubscribeLocalEvent<MicroFiberScannerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<MicroFiberScannerComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<MicroFiberScannerComponent, MicroFiberScannerSetModeMessage>(OnSetMode);
    }

    private void OnBeforeRangedInteract(Entity<MicroFiberScannerComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target == null)
            return;

        // Consume the click before the target handles it and deposits the operator's contact evidence.
        args.Handled = true;
        StartScan(ent, args.User, args.Target.Value);
    }

    protected virtual void StartScan(Entity<MicroFiberScannerComponent> ent, EntityUid user, EntityUid target)
    {
    }

    private void OnInsertAttempt(Entity<MicroFiberScannerComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (args.Cancelled || args.SlotEntity != ent.Owner || args.Slot.ID != ent.Comp.SampleSlot)
            return;

        if (!CanInsertCapsule(args.Item))
            args.Cancelled = true;
    }

    /// <summary>
    /// The server checks the sample itself. Clients predict using only the public fill indicator.
    /// </summary>
    protected abstract bool CanInsertCapsule(EntityUid item);

    private void OnSetMode(Entity<MicroFiberScannerComponent> ent, ref MicroFiberScannerSetModeMessage args)
    {
        if (args.Mode != MicroFiberScannerMode.SurfaceTraces && args.Mode != MicroFiberScannerMode.OwnSample)
            return;

        if (Hands.GetActiveItem(args.Actor) != ent.Owner)
            return;

        if (!_blocker.CanInteract(args.Actor, ent.Owner))
            return;

        if (!_blocker.CanUseHeldEntity(args.Actor, ent.Owner))
            return;

        SetMode(ent, args.Mode, args.Actor);
    }

    private void SetMode(Entity<MicroFiberScannerComponent> ent, MicroFiberScannerMode mode, EntityUid user)
    {
        if (ent.Comp.Mode == mode)
            return;

        if (DoAfter.IsRunning(ent.Comp.ActiveScan))
            DoAfter.Cancel(ent.Comp.ActiveScan);

        ent.Comp.Mode = mode;
        Dirty(ent);
        Popup.PopupClient(Loc.GetString("micro-fiber-scanner-mode-selected", ("mode", GetModeName(mode))),
            ent, user);
    }

    private void OnExamined(Entity<MicroFiberScannerComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushText(Loc.GetString("micro-fiber-scanner-mode-selected", ("mode", GetModeName(ent.Comp.Mode))));
        args.PushText(Loc.GetString("micro-fiber-scanner-switch-hint"));
    }

    /// <summary>
    /// Localized scanner setting recorded with a collected sample.
    /// </summary>
    public static string GetModeName(MicroFiberScannerMode mode)
    {
        return Robust.Shared.Localization.Loc.GetString(mode == MicroFiberScannerMode.SurfaceTraces
            ? "micro-fiber-scanner-mode-surface"
            : "micro-fiber-scanner-mode-own");
    }
}
