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
    [Dependency] private GloveMicroFiberSwabSystem _swabs = default!;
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
        if (ent.Comp.AnalyzingSwab == null)
            return;

        if (!TryGetSample(ent, out var sample))
        {
            CancelPendingAnalysis(ent);
            return;
        }

        if (sample.Owner != ent.Comp.AnalyzingSwab.Value || !sample.Comp.Used)
        {
            CancelPendingAnalysis(ent);
            return;
        }

        if (_timing.CurTime < ent.Comp.AnalysisFinishAt)
            return;

        CompleteAnalysis(ent, sample);
    }

    private void CompleteAnalysis(
        Entity<MicroFiberAnalyzerComponent> ent,
        Entity<GloveMicroFiberSwabComponent> sample)
    {
        var id = ent.Comp.History.Count + 1;
        var identifier = $"{_gameTicker.RoundId}-{ent.Owner.Id}-{id}";
        ent.Comp.History.Add(new MicroFiberAnalyzerHistoryEntry(id, [.. sample.Comp.GloveMicroFibers],
            description: ent.Comp.PendingDescription,
            identifier: identifier,
            sourceName: sample.Comp.SourceName,
            storageMicroFibers: [.. sample.Comp.StorageMicroFibers],
            analyzedAt: _gameTicker.RoundDuration()));
        var analyst = ent.Comp.Analyst;
        ResetAnalysis(ent);
        ClearAndReturnSwab(ent, sample, analyst);
    }

    private void ClearAndReturnSwab(Entity<MicroFiberAnalyzerComponent> ent,
        Entity<GloveMicroFiberSwabComponent> sample, EntityUid? user)
    {
        sample.Comp.GloveMicroFibers.Clear();
        sample.Comp.StorageMicroFibers.Clear();
        sample.Comp.SourceName = string.Empty;
        sample.Comp.Used = false;
        _appearance.SetData(sample, ToggleableVisuals.Enabled, false);
        ent.Comp.PendingDescription = string.Empty;

        var prototype = MetaData(sample).EntityPrototype;
        if (prototype != null)
            _metadata.SetEntityName(sample, prototype.Name);

        // The machine must release the capsule even if the operator can no longer pick it up.
        if (!_itemSlots.TryEject(ent, ent.Comp.SampleSlot, null, out var item))
        {
            SendResults(ent);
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
        SendResults(ent);
    }

    private void OnInserted(Entity<MicroFiberAnalyzerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        ent.Comp.Insertion++;
        ent.Comp.PendingDescription = string.Empty;
        SendResults(ent);
    }

    private void OnRemoved(Entity<MicroFiberAnalyzerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.SampleSlot)
            return;

        if (ent.Comp.AnalyzingSwab == args.Entity)
            CancelAnalysis(ent);

        ent.Comp.PendingDescription = string.Empty;
        SendResults(ent);
    }

    private void ResetAnalysis(Entity<MicroFiberAnalyzerComponent> ent)
    {
        ent.Comp.AnalyzingSwab = null;
        ent.Comp.Analyst = null;
        _appearance.SetData(ent, MicroFiberAnalyzerVisuals.Analyzing, false);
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

        if (!TryGetRequestedSample(ent, args.Swab, out var sample, requireUsed: args.Clear))
            return;

        if (args.Clear)
        {
            if (ent.Comp.AnalyzingSwab != null)
                return;

            ClearAndReturnSwab(ent, sample, args.Actor);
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

        if (ent.Comp.AnalyzingSwab != null)
            return;

        if (!TryGetRequestedSample(ent, args.Swab, out var sample))
            return;

        ent.Comp.PendingDescription = args.Description;
        ent.Comp.AnalyzingSwab = sample.Owner;
        ent.Comp.Analyst = args.Actor;
        _appearance.SetData(ent, MicroFiberAnalyzerVisuals.Analyzing, true);
        ent.Comp.AnalysisStartedAt = _timing.CurTime;
        ent.Comp.AnalysisFinishAt = _timing.CurTime + ent.Comp.AnalysisDuration;
        SendResults(ent);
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
            SetPendingDescription(ent, args.Swab, args.Description);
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
        MicroFiberSwabId? requestedSwab,
        string description)
    {
        if (!TryGetRequestedSample(ent, requestedSwab, out _))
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

    private bool TryGetRequestedSample(
        Entity<MicroFiberAnalyzerComponent> ent,
        MicroFiberSwabId? requestedSwab,
        out Entity<GloveMicroFiberSwabComponent> sample,
        bool requireUsed = true)
    {
        sample = default;
        if (requestedSwab == null || requestedSwab.Value.Insertion != ent.Comp.Insertion)
            return false;

        if (!TryGetSample(ent, out sample))
            return false;

        if (requireUsed && !sample.Comp.Used)
            return false;

        return requestedSwab.Value.Entity == GetNetEntity(sample.Owner);
    }

    private bool TryGetSample(Entity<MicroFiberAnalyzerComponent> ent,
        out Entity<GloveMicroFiberSwabComponent> sample)
    {
        return _swabs.TryGetSwab(ent.Owner, ent.Comp.SampleSlot, out sample);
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
        var hasSwab = TryGetSample(ent, out var sample);
        var used = hasSwab && sample.Comp.Used;
        return new MicroFiberAnalyzerResultsMessage
        {
            HasSwab = hasSwab,
            Used = used,
            PrintReadyAt = ent.Comp.PrintReadyAt,
            PrintCooldown = ent.Comp.PrintCooldown,
            History = history,
            IsAnalyzing = ent.Comp.AnalyzingSwab != null,
            AnalysisStartedAt = ent.Comp.AnalysisStartedAt,
            AnalysisFinishAt = ent.Comp.AnalysisFinishAt,
            PendingDescription = ent.Comp.PendingDescription,
            PendingSwab = hasSwab ? new MicroFiberSwabId(GetNetEntity(sample.Owner), ent.Comp.Insertion) : null,
            PrinterStatus = ent.Comp.PrinterStatus,
            AnalyzerId = ent.Owner.Id,
            PendingSourceName = hasSwab ? sample.Comp.SourceName : string.Empty,
        };
    }
}
