// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.DeviceLinking.Systems;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.SS220.Forensics.Components;
using Content.Server.SS220.Photocopier;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.SS220.Forensics;
using Content.Shared.Toggleable;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Analyzes physical glove-trace samples and retains private snapshots for later viewing and printing.
/// </summary>
public sealed partial class MicroFiberAnalyzerSystem : EntitySystem
{
    [Dependency] private GloveMicroFiberCapsuleSystem _capsules = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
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
    [Dependency] private IPrototypeManager _prototype = default!;

    private static readonly TimeSpan PrinterCheckInterval = TimeSpan.FromMilliseconds(250);
    private TimeSpan _nextPrinterCheck;

    public override void Initialize()
    {
        base.Initialize();

        InitializePrinting();
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MapInitEvent>(OnMapInit);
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

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var checkPrinter = _timing.CurTime >= _nextPrinterCheck;
        if (checkPrinter)
            _nextPrinterCheck = _timing.CurTime + PrinterCheckInterval;

        var query = EntityQueryEnumerator<MicroFiberAnalyzerComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            Entity<MicroFiberAnalyzerComponent> ent = (uid, component);
            if (checkPrinter && component.LinkedPhotocopier != null && _ui.IsUiOpen(uid, MicroFiberAnalyzerUiKey.Key))
                UpdatePrinterStatus(ent);

            UpdateAnalysis(ent);
        }
    }

    private void UpdateAnalysis(Entity<MicroFiberAnalyzerComponent> ent)
    {
        if (ent.Comp.AnalyzingCapsule == null)
            return;

        if (!TryGetCapsule(ent, out var capsule))
        {
            CancelPendingAnalysis(ent);
            return;
        }

        if (capsule.Owner != ent.Comp.AnalyzingCapsule.Value || !capsule.Comp.Used)
        {
            CancelPendingAnalysis(ent);
            return;
        }

        if (_timing.CurTime < ent.Comp.AnalysisFinishAt)
            return;

        CompleteAnalysis(ent, capsule);
    }

    private void CompleteAnalysis(
        Entity<MicroFiberAnalyzerComponent> ent,
        Entity<GloveMicroFiberCapsuleComponent> capsule)
    {
        var id = ent.Comp.History.Count + 1;
        var identifier = $"{_gameTicker.RoundId}-{ent.Owner.Id}-{id}";
        ent.Comp.History.Add(new MicroFiberAnalyzerHistoryEntry(id, [.. capsule.Comp.GloveMicroFibers],
            description: ent.Comp.PendingDescription,
            identifier: identifier,
            sourceName: capsule.Comp.SourceName,
            storageMicroFibers: [.. capsule.Comp.StorageMicroFibers],
            analyzedAt: _gameTicker.RoundDuration()));
        var analyst = ent.Comp.Analyst;
        ResetAnalysis(ent);
        ClearAndReturnCapsule(ent, capsule, analyst);
    }

    private void ClearAndReturnCapsule(Entity<MicroFiberAnalyzerComponent> ent,
        Entity<GloveMicroFiberCapsuleComponent> capsule, EntityUid? user)
    {
        capsule.Comp.GloveMicroFibers.Clear();
        capsule.Comp.StorageMicroFibers.Clear();
        capsule.Comp.SourceName = string.Empty;
        capsule.Comp.Used = false;
        _appearance.SetData(capsule, ToggleableVisuals.Enabled, false);
        ent.Comp.PendingDescription = string.Empty;

        var prototype = MetaData(capsule).EntityPrototype;
        if (prototype != null)
            _metadata.SetEntityName(capsule, prototype.Name);

        // The machine must release the capsule even if the operator can no longer pick it up.
        if (!_itemSlots.TryEject(ent, ent.Comp.SampleSlot, null, out var item))
        {
            RefreshCapsuleState(ent);
            return;
        }

        if (user == null || TerminatingOrDeleted(user.Value))
            return;

        if (!_ui.IsUiOpen(ent.Owner, MicroFiberAnalyzerUiKey.Key, user.Value))
            return;

        if (!_interaction.InRangeAndAccessible(user.Value, ent.Owner))
            return;

        _hands.PickupOrDrop(user.Value, item.Value, suppressPickupSound: true);
    }

    private void CancelPendingAnalysis(Entity<MicroFiberAnalyzerComponent> ent)
    {
        CancelAnalysis(ent);
        ent.Comp.PendingDescription = string.Empty;
        RefreshCapsuleState(ent);
    }

    private void OnInserted(Entity<MicroFiberAnalyzerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        ent.Comp.Insertion++;
        ent.Comp.PendingDescription = string.Empty;
        RefreshCapsuleState(ent);
    }

    private void OnRemoved(Entity<MicroFiberAnalyzerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        if (ent.Comp.AnalyzingCapsule == args.Entity)
            CancelAnalysis(ent);

        ent.Comp.PendingDescription = string.Empty;
        RefreshCapsuleState(ent);
    }

    private void RefreshCapsuleState(Entity<MicroFiberAnalyzerComponent> ent)
    {
        _appearance.SetData(ent, MicroFiberAnalyzerVisuals.State, GetVisualState(ent));
        SendResults(ent);
    }

    private MicroFiberAnalyzerState GetVisualState(Entity<MicroFiberAnalyzerComponent> ent)
    {
        if (!TryGetCapsule(ent, out var capsule))
            return MicroFiberAnalyzerState.Idle;

        if (!capsule.Comp.Used)
            return MicroFiberAnalyzerState.EmptyCapsule;

        if (ent.Comp.AnalyzingCapsule == capsule.Owner)
            return MicroFiberAnalyzerState.Analyzing;

        return MicroFiberAnalyzerState.Loaded;
    }

    private void ResetAnalysis(Entity<MicroFiberAnalyzerComponent> ent)
    {
        ent.Comp.AnalyzingCapsule = null;
        ent.Comp.Analyst = null;
        ent.Comp.AnalysisStartedAt = TimeSpan.Zero;
        ent.Comp.AnalysisFinishAt = TimeSpan.Zero;
    }

    private void CancelAnalysis(Entity<MicroFiberAnalyzerComponent> ent)
    {
        ResetAnalysis(ent);
        _audio.PlayPvs(ent.Comp.SoundDeny, ent);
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

        ent.Comp.LinkedPhotocopier ??= FindLinkedPhotocopier(ent);
        UpdatePrinterStatus(ent);
        _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, GetResults(ent), args.Actor);
    }

    private void OnEject(Entity<MicroFiberAnalyzerComponent> ent, ref MicroFiberAnalyzerEjectMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (!TryGetRequestedCapsule(ent, args.Capsule, out var capsule, requireUsed: args.Clear))
            return;

        if (args.Clear)
        {
            if (ent.Comp.AnalyzingCapsule != null)
                return;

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

        if (!IsDescriptionValid(args.Description))
            return;

        if (ent.Comp.AnalyzingCapsule != null)
            return;

        if (!TryGetRequestedCapsule(ent, args.Capsule, out var capsule))
            return;

        ent.Comp.PendingDescription = args.Description;
        ent.Comp.AnalyzingCapsule = capsule.Owner;
        ent.Comp.Analyst = args.Actor;
        ent.Comp.AnalysisStartedAt = _timing.CurTime;
        ent.Comp.AnalysisFinishAt = _timing.CurTime + ent.Comp.AnalysisDuration;
        RefreshCapsuleState(ent);
    }

    private void OnSetDescription(Entity<MicroFiberAnalyzerComponent> ent,
        ref MicroFiberAnalyzerSetDescriptionMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (!IsDescriptionValid(args.Description))
            return;

        if (args.SampleId == null)
        {
            SetPendingDescription(ent, args.Capsule, args.Description);
            return;
        }

        SetStoredDescription(ent, args.SampleId.Value, args.Description);
    }

    private static bool IsDescriptionValid(string? description)
    {
        if (description == null)
            return false;

        if (description.Length > MicroFiberAnalyzerUi.MaxDescriptionLength)
            return false;

        return true;
    }

    private void SetPendingDescription(
        Entity<MicroFiberAnalyzerComponent> ent,
        MicroFiberCapsuleId? requestedCapsule,
        string description)
    {
        if (!TryGetRequestedCapsule(ent, requestedCapsule, out _))
            return;

        ent.Comp.PendingDescription = description;
        SendResults(ent);
    }

    private void SetStoredDescription(Entity<MicroFiberAnalyzerComponent> ent, int sampleId, string description)
    {
        var index = ent.Comp.History.FindIndex(entry => entry.Id == sampleId);
        if (index < 0)
            return;

        var stored = ent.Comp.History[index];
        ent.Comp.History[index] = stored.WithDescription(description);
        SendResults(ent);
    }

    private bool TryGetRequestedCapsule(
        Entity<MicroFiberAnalyzerComponent> ent,
        MicroFiberCapsuleId? requestedCapsule,
        out Entity<GloveMicroFiberCapsuleComponent> capsule,
        bool requireUsed = true)
    {
        capsule = default;
        if (requestedCapsule == null || requestedCapsule.Value.Insertion != ent.Comp.Insertion)
            return false;

        if (!TryGetCapsule(ent, out capsule))
            return false;

        if (requireUsed && !capsule.Comp.Used)
            return false;

        return requestedCapsule.Value.Entity == GetNetEntity(capsule.Owner);
    }

    private bool TryGetCapsule(Entity<MicroFiberAnalyzerComponent> ent,
        out Entity<GloveMicroFiberCapsuleComponent> capsule)
    {
        return _capsules.TryGetCapsule(ent.Owner, ent.Comp.SampleSlot, out capsule);
    }

    private bool CanAccess(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor)
    {
        var range = _ui.GetUiRange(ent.Owner, MicroFiberAnalyzerUiKey.Key);
        if (range <= 0)
            return _interaction.IsAccessible(actor, ent.Owner);

        if (HasComp<IgnoreUIRangeComponent>(actor))
            return true;

        return _interaction.InRangeAndAccessible(actor, ent.Owner, range);
    }

    private void SendResults(Entity<MicroFiberAnalyzerComponent> ent)
    {
        MicroFiberAnalyzerResultsMessage? results = null;
        foreach (var actor in _ui.GetActors(ent.Owner, MicroFiberAnalyzerUiKey.Key))
        {
            if (!CanAccess(ent, actor))
                continue;

            results ??= GetResults(ent);
            _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, results, actor);
        }
    }

    private MicroFiberAnalyzerResultsMessage GetResults(Entity<MicroFiberAnalyzerComponent> ent)
    {
        List<MicroFiberAnalyzerHistoryEntry> history = [.. ent.Comp.History];
        var hasCapsule = TryGetCapsule(ent, out var capsule);
        var used = hasCapsule && capsule.Comp.Used;
        return new MicroFiberAnalyzerResultsMessage
        {
            HasCapsule = hasCapsule,
            Used = used,
            PrintReadyAt = ent.Comp.PrintReadyAt,
            PrintCooldown = ent.Comp.PrintCooldown,
            History = history,
            IsAnalyzing = ent.Comp.AnalyzingCapsule != null,
            AnalysisStartedAt = ent.Comp.AnalysisStartedAt,
            AnalysisFinishAt = ent.Comp.AnalysisFinishAt,
            PendingDescription = ent.Comp.PendingDescription,
            PendingCapsule = hasCapsule
                ? new MicroFiberCapsuleId(GetNetEntity(capsule.Owner), ent.Comp.Insertion)
                : null,
            PrinterStatus = ent.Comp.PrinterStatus,
            AnalyzerId = ent.Owner.Id,
            PendingSourceName = hasCapsule ? capsule.Comp.SourceName : string.Empty,
        };
    }
}
