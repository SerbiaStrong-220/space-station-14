// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.DeviceLinking.Systems;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.SS220.Forensics.Components;
using Content.Server.SS220.Photocopier;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.SS220.Forensics;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Analyzes physical microfiber samples and retains private snapshots for later viewing and printing.
/// </summary>
public sealed partial class MicroFiberAnalyzerSystem : EntitySystem
{
    [Dependency] private MicroFiberCapsuleSystem _capsules = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private DeviceLinkSystem _deviceLink = default!;
    [Dependency] private PhotocopierSystem _photocopier = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializePrinting();
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ActiveMicroFiberAnalyzerComponent, ComponentShutdown>(OnActiveShutdown);
        SubscribeLocalEvent<ActiveMicroFiberAnalyzerComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, BoundUserInterfaceMessageAttempt>(OnUiMessageAttempt);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerRequestResultsMessage>(
            OnRequestResults);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerEjectMessage>(OnEject);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerAnalyzeMessage>(OnAnalyze);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerSetDescriptionMessage>(
            OnSetDescription);
    }

    private void OnMapInit(Entity<MicroFiberAnalyzerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.LinkedPhotocopier = FindLinkedPhotocopier(ent);
        RefreshCapsuleState(ent);
    }

    private void OnShutdown(Entity<MicroFiberAnalyzerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<ActiveMicroFiberAnalyzerComponent>(ent);
    }

    private void OnActiveShutdown(Entity<ActiveMicroFiberAnalyzerComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.PendingSnapshotActor = null;
        if (ent.Comp.AnalyzingCapsule == null)
            return;

        if (TerminatingOrDeleted(ent) || !TryComp<MicroFiberAnalyzerComponent>(ent, out var analyzer))
        {
            ent.Comp.AnalysisStream = _audio.Stop(ent.Comp.AnalysisStream);
            return;
        }

        if (analyzer.LifeStage != ComponentLifeStage.Running)
        {
            ResetAnalysis((ent.Owner, analyzer, ent.Comp));
            return;
        }

        CancelAnalysis((ent.Owner, analyzer, ent.Comp));
    }

    private void OnPowerChanged(Entity<ActiveMicroFiberAnalyzerComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            RemCompDeferred(ent, ent.Comp);
    }

    private bool HasPower(EntityUid uid)
    {
        return TryComp<ApcPowerReceiverComponent>(uid, out var receiver) && receiver.Powered;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveMicroFiberAnalyzerComponent, MicroFiberAnalyzerComponent>();
        while (query.MoveNext(out var uid, out var active, out var analyzer))
        {
            if (active.AnalyzingCapsule != null && _timing.CurTime >= active.AnalysisFinishAt)
                FinishAnalysis((uid, analyzer, active));

            if (active.PendingSnapshotActor != null && _timing.CurTime >= analyzer.SnapshotReadyAt)
            {
                var actor = active.PendingSnapshotActor.Value;
                active.PendingSnapshotActor = null;
                SendPendingSnapshot((uid, analyzer), actor);
            }

            RemoveIfIdle((uid, active));
        }
    }

    private void RemoveIfIdle(Entity<ActiveMicroFiberAnalyzerComponent> ent)
    {
        if (ent.Comp.AnalyzingCapsule == null && ent.Comp.PendingSnapshotActor == null)
            RemCompDeferred(ent, ent.Comp);
    }

    private void SendPendingSnapshot(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor)
    {
        if (TerminatingOrDeleted(actor) || !_ui.IsUiOpen(ent.Owner, MicroFiberAnalyzerUiKey.Key, actor))
            return;

        if (!CanAccess(ent, actor))
            return;

        SendSnapshot(ent, actor);
    }

    private void FinishAnalysis(Entity<MicroFiberAnalyzerComponent, ActiveMicroFiberAnalyzerComponent> ent)
    {
        var (_, analyzer, active) = ent;
        if (!HasPower(ent) || !TryGetCapsule(ent, out var capsule))
        {
            CancelAnalysis(ent);
            return;
        }

        if (capsule.Owner != active.AnalyzingCapsule || !capsule.Comp.Used ||
            EntityManager.IsQueuedForDeletion(capsule.Owner))
        {
            CancelAnalysis(ent);
            return;
        }

        var id = analyzer.History.Count + 1;
        var identifier = $"{_gameTicker.RoundId}-{ent.Owner.Id}-{id}";
        var sample = new MicroFiberAnalyzerHistoryEntry(id, [.. capsule.Comp.GloveMicroFibers],
            capsule.Comp.Mode, capsule.Comp.CollectedAt,
            identifier: identifier,
            sourceName: capsule.Comp.SourceName,
            storageMicroFibers: [.. capsule.Comp.StorageMicroFibers],
            analyzedAt: _gameTicker.RoundDuration());
        analyzer.History.Add(sample);
        analyzer.HistoryRevision++;
        analyzer.PendingHistoryEntry = sample;
        var analyst = active.Analyst;
        ResetAnalysis(ent);
        _audio.PlayPvs(analyzer.SoundComplete, ent);
        ClearAndReturnCapsule(ent, capsule, analyst);
    }

    private void ClearAndReturnCapsule(Entity<MicroFiberAnalyzerComponent> ent,
        Entity<MicroFiberCapsuleComponent> capsule, EntityUid? user)
    {
        _capsules.Clear((capsule.Owner, capsule.Comp));

        // The machine must release the capsule even if the operator can no longer pick it up.
        if (!_itemSlots.TryEject(ent, ent.Comp.SampleSlot, null, out var item))
        {
            RefreshCapsuleState(ent);
            return;
        }

        if (user == null || TerminatingOrDeleted(user.Value))
            return;

        if (!IsCurrentOperator(ent.Owner, user.Value))
            return;

        if (!_ui.IsUiOpen(ent.Owner, MicroFiberAnalyzerUiKey.Key, user.Value))
            return;

        if (!_interaction.InRangeAndAccessible(user.Value, ent.Owner))
            return;

        _hands.PickupOrDrop(user.Value, item.Value, suppressPickupSound: true);
    }

    private void OnInserted(Entity<MicroFiberAnalyzerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        ent.Comp.Insertion++;
        RefreshCapsuleState(ent);
    }

    private void OnRemoved(Entity<MicroFiberAnalyzerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        if (TerminatingOrDeleted(ent))
            return;

        if (TryComp<ActiveMicroFiberAnalyzerComponent>(ent, out var active) && active.AnalyzingCapsule == args.Entity)
        {
            CancelAnalysis((ent.Owner, ent.Comp, active));
            RemoveIfIdle((ent.Owner, active));
            return;
        }

        RefreshCapsuleState(ent);
    }

    private void RefreshCapsuleState(Entity<MicroFiberAnalyzerComponent> ent)
    {
        _appearance.SetData(ent, MicroFiberAnalyzerVisuals.State, GetVisualState(ent));
        var added = ent.Comp.PendingHistoryEntry;
        ent.Comp.PendingHistoryEntry = null;
        SendResults(ent, added);
    }

    private MicroFiberAnalyzerState GetVisualState(Entity<MicroFiberAnalyzerComponent> ent)
    {
        if (!TryGetCapsule(ent, out var capsule))
            return MicroFiberAnalyzerState.Idle;

        if (!capsule.Comp.Used)
            return MicroFiberAnalyzerState.EmptyCapsule;

        if (CompOrNull<ActiveMicroFiberAnalyzerComponent>(ent)?.AnalyzingCapsule == capsule.Owner)
            return MicroFiberAnalyzerState.Analyzing;

        return MicroFiberAnalyzerState.Loaded;
    }

    private void ResetAnalysis(Entity<MicroFiberAnalyzerComponent, ActiveMicroFiberAnalyzerComponent> ent)
    {
        var (_, analyzer, active) = ent;
        if (TryComp<ItemSlotsComponent>(ent, out var slots))
            _itemSlots.SetLock(ent, analyzer.SampleSlot, false, slots);

        active.AnalysisStream = _audio.Stop(active.AnalysisStream);
        active.AnalyzingCapsule = null;
        active.Analyst = null;
        active.AnalysisStartedAt = TimeSpan.Zero;
        active.AnalysisFinishAt = TimeSpan.Zero;
    }

    private void CancelAnalysis(Entity<MicroFiberAnalyzerComponent, ActiveMicroFiberAnalyzerComponent> ent)
    {
        ResetAnalysis(ent);
        _audio.PlayPvs(ent.Comp1.SoundDeny, ent);
        RefreshCapsuleState(ent);
    }

    private void OnUiMessageAttempt(Entity<MicroFiberAnalyzerComponent> ent,
        ref BoundUserInterfaceMessageAttempt args)
    {
        if (!Equals(args.UiKey, MicroFiberAnalyzerUiKey.Key))
            return;

        if (!CanAccess(ent, args.Actor))
            args.Cancel();
    }

    private void OnRequestResults(Entity<MicroFiberAnalyzerComponent> ent,
        ref MicroFiberAnalyzerRequestResultsMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        // A client waiting for a snapshot ignores deltas, so defer repeated requests instead of dropping them.
        if (_timing.CurTime < ent.Comp.SnapshotReadyAt)
        {
            EnsureComp<ActiveMicroFiberAnalyzerComponent>(ent).PendingSnapshotActor = args.Actor;
            return;
        }

        if (TryComp<ActiveMicroFiberAnalyzerComponent>(ent, out var active) && active.PendingSnapshotActor != null)
        {
            active.PendingSnapshotActor = null;
            RemoveIfIdle((ent.Owner, active));
        }

        SendSnapshot(ent, args.Actor);
    }

    private void SendSnapshot(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor)
    {
        ent.Comp.SnapshotReadyAt = _timing.CurTime + ent.Comp.SnapshotCooldown;
        ent.Comp.LinkedPhotocopier ??= FindLinkedPhotocopier(ent);
        UpdatePrinterStatus(ent);
        _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, GetResults(ent, snapshot: true), actor);
    }

    private void OnEject(Entity<MicroFiberAnalyzerComponent> ent, ref MicroFiberAnalyzerEjectMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (!TryGetRequestedCapsule(ent, args.Capsule, out var capsule, requireUsed: args.Clear))
            return;

        if (args.Clear)
        {
            ClearAndReturnCapsule(ent, capsule, args.Actor);
            return;
        }

        if (!_itemSlots.TryGetSlot(ent, ent.Comp.SampleSlot, out var slot))
            return;

        if (!_itemSlots.TryEjectToHands(ent, slot, args.Actor))
            _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, GetResults(ent), args.Actor);
    }

    private void OnAnalyze(Entity<MicroFiberAnalyzerComponent> ent, ref MicroFiberAnalyzerAnalyzeMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (!TryGetRequestedCapsule(ent, args.Capsule, out var capsule))
            return;

        var active = EnsureComp<ActiveMicroFiberAnalyzerComponent>(ent);
        _itemSlots.SetLock(ent, ent.Comp.SampleSlot, true);
        active.AnalyzingCapsule = capsule.Owner;
        active.Analyst = args.Actor;
        active.AnalysisStartedAt = _timing.CurTime;
        active.AnalysisFinishAt = _timing.CurTime + ent.Comp.AnalysisDuration;
        active.AnalysisStream = _audio.PlayPvs(ent.Comp.SoundAnalysis, ent)?.Entity;
        RefreshCapsuleState(ent);
    }

    private void OnSetDescription(Entity<MicroFiberAnalyzerComponent> ent,
        ref MicroFiberAnalyzerSetDescriptionMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (args.Description == null || args.Description.Length > MicroFiberAnalyzerUi.MaxDescriptionLength)
            return;

        if (!TryGetHistoryEntry(ent.Comp, args.SampleId, out var stored, out var index))
            return;

        if (stored.DescriptionRevision != args.ExpectedRevision)
        {
            _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, GetResults(ent), args.Actor);
            return;
        }

        if (stored.Description == args.Description)
            return;

        ent.Comp.History[index] = stored.WithDescription(args.Description);
        ent.Comp.HistoryRevision++;
        var edit = new MicroFiberDescriptionUpdate(args.SampleId, args.Description);
        SendResults(ent, edit: edit, editor: args.Actor);
    }

    private static bool TryGetHistoryEntry(MicroFiberAnalyzerComponent analyzer, int sampleId,
        out MicroFiberAnalyzerHistoryEntry entry, out int index)
    {
        entry = null!;
        index = -1;
        if (sampleId <= 0 || sampleId > analyzer.History.Count)
            return false;

        // Sample IDs are one-based and history is append-only.
        index = sampleId - 1;
        entry = analyzer.History[index];
        return true;
    }

    private bool TryGetRequestedCapsule(
        Entity<MicroFiberAnalyzerComponent> ent,
        MicroFiberCapsuleId? requestedCapsule,
        out Entity<MicroFiberCapsuleComponent> capsule,
        bool requireUsed = true)
    {
        capsule = default;
        if (requestedCapsule == null || requestedCapsule.Value.Insertion != ent.Comp.Insertion)
            return false;

        if (CompOrNull<ActiveMicroFiberAnalyzerComponent>(ent)?.AnalyzingCapsule != null)
            return false;

        if (!_capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out capsule, requireUnlocked: true))
            return false;

        if (requireUsed && !capsule.Comp.Used)
            return false;

        return requestedCapsule.Value.Entity == GetNetEntity(capsule.Owner);
    }

    private bool TryGetCapsule(Entity<MicroFiberAnalyzerComponent> ent,
        out Entity<MicroFiberCapsuleComponent> capsule)
    {
        return _capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out capsule);
    }

    private bool IsCurrentOperator(EntityUid uid, EntityUid actor)
    {
        return TryComp<ActivatableUIComponent>(uid, out var ui) && ui.CurrentSingleUser == actor;
    }

    private bool CanAccess(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor)
    {
        if (!IsCurrentOperator(ent.Owner, actor))
            return false;

        if (!HasPower(ent))
            return false;

        var range = _ui.GetUiRange(ent.Owner, MicroFiberAnalyzerUiKey.Key);
        if (range <= 0)
            return _interaction.IsAccessible(actor, ent.Owner);

        if (HasComp<IgnoreUIRangeComponent>(actor))
            return true;

        return _interaction.InRangeAndAccessible(actor, ent.Owner, range);
    }

    private void SendResults(Entity<MicroFiberAnalyzerComponent> ent,
        MicroFiberAnalyzerHistoryEntry? added = null,
        MicroFiberDescriptionUpdate? edit = null,
        EntityUid? editor = null)
    {
        MicroFiberAnalyzerResultsMessage? results = null;
        foreach (var actor in _ui.GetActors(ent.Owner, MicroFiberAnalyzerUiKey.Key))
        {
            if (!CanAccess(ent, actor))
                continue;

            if (actor == editor && edit != null)
            {
                var confirmation = GetResults(ent, edit: edit.Value with { OwnEdit = true });
                _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, confirmation, actor);
                continue;
            }

            results ??= GetResults(ent, added: added, edit: edit);
            _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, results, actor);
        }
    }

    private MicroFiberAnalyzerResultsMessage GetResults(Entity<MicroFiberAnalyzerComponent> ent,
        bool snapshot = false,
        MicroFiberAnalyzerHistoryEntry? added = null,
        MicroFiberDescriptionUpdate? edit = null)
    {
        var active = CompOrNull<ActiveMicroFiberAnalyzerComponent>(ent);
        var hasCapsule = TryGetCapsule(ent, out var capsule);
        var used = hasCapsule && capsule.Comp.Used;
        return new MicroFiberAnalyzerResultsMessage
        {
            HasCapsule = hasCapsule,
            Used = used,
            PrintReadyAt = ent.Comp.PrintReadyAt,
            PrintCooldown = ent.Comp.PrintCooldown,
            HistoryRevision = ent.Comp.HistoryRevision,
            History = snapshot ? [.. ent.Comp.History] : null,
            AddedSample = added,
            DescriptionUpdate = edit,
            IsAnalyzing = active?.AnalyzingCapsule != null,
            AnalysisStartedAt = active?.AnalysisStartedAt ?? TimeSpan.Zero,
            AnalysisFinishAt = active?.AnalysisFinishAt ?? TimeSpan.Zero,
            PendingCapsule = hasCapsule
                ? new MicroFiberCapsuleId(GetNetEntity(capsule.Owner), ent.Comp.Insertion)
                : null,
            PrinterStatus = ent.Comp.PrinterStatus,
            AnalyzerId = ent.Owner.Id,
            PendingSourceName = hasCapsule ? capsule.Comp.SourceName : string.Empty,
            PendingMode = used ? capsule.Comp.Mode : default,
            PendingCollectedAt = used ? capsule.Comp.CollectedAt : TimeSpan.Zero,
        };
    }
}
