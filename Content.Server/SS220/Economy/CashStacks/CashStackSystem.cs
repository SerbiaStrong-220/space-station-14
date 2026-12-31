// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Stack;
using Content.Server.SS220.Banking.Systems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Economy.CashStacks;

/// <summary>
/// Splits legacy oversized physical cash denominations without changing their total value.
/// </summary>
public sealed partial class CashStackSystem : EntitySystem
{
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private BankCertificateSystem _certificates = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _metadata = default!;

    private static readonly ProtoId<StackPrototype> Credit = "Credit";
    private static readonly ProtoId<StackPrototype> FakeCredit = "FakeCredit";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CashStackNormalizerComponent, MapInitEvent>(OnStackMapInit);
        SubscribeLocalEvent<CashStackNormalizerComponent, EntParentChangedMessage>(OnStackParentChanged);
        SubscribeLocalEvent<CashStackNormalizerComponent, EntGotInsertedIntoContainerMessage>(OnStackInserted);
        SubscribeLocalEvent<CashStackNormalizerComponent, MapUidChangedEvent>(OnStackMapChanged);
        SubscribeLocalEvent<CashStackNormalizerComponent, MetaFlagRemoveAttemptEvent>(OnMetaFlagRemoveAttempt);
        SubscribeLocalEvent<CashStackNormalizerComponent, ComponentRemove>(OnNormalizerRemoved);
        SubscribeLocalEvent<CashOverflowEvent>(OnCashOverflow);
    }

    /// <summary>
    /// Pays a real credit amount in capped physical stacks or, for large payouts, bearer certificates.
    /// </summary>
    public bool TryPay(int amount, EntityCoordinates coordinates, bool splitForPirateMarket = false)
    {
        if (amount <= 0 || !coordinates.IsValid(EntityManager) || _transform.ToMapCoordinates(coordinates).MapId == MapId.Nullspace)
            return false;

        var issued = new List<EntityUid>();
        try
        {
            if (amount > BankCertificateSystem.PhysicalCashLimit)
                return _certificates.Issue(amount, coordinates, splitForPirateMarket).Count != 0;

            var maxCount = Math.Clamp(_stacks.GetMaxCount(Credit), 1, 1000);
            while (amount > 0)
            {
                var count = Math.Min(amount, maxCount);
                issued.Add(_stacks.SpawnAtPosition(count, Credit, coordinates));
                amount -= count;
            }

            return true;
        }
        catch (Exception exception)
        {
            foreach (var item in issued)
                QueueDel(item);

            Log.Error($"Cash payout at {coordinates} failed: {exception}");
            return false;
        }
    }

    private void OnStackMapInit(Entity<CashStackNormalizerComponent> cash, ref MapInitEvent args)
    {
        if (TryComp<StackComponent>(cash, out var stack))
            Normalize(cash, stack);
    }

    private void OnStackParentChanged(Entity<CashStackNormalizerComponent> cash, ref EntParentChangedMessage args)
    {
        // Insert events run once the container registration and storage layout are finished.
        if (LifeStage(cash.Owner) < EntityLifeStage.MapInitialized || _containers.IsEntityInContainer(cash.Owner))
            return;

        if (TryComp<StackComponent>(cash, out var stack))
            Normalize(cash, stack);
    }

    private void OnStackInserted(Entity<CashStackNormalizerComponent> cash, ref EntGotInsertedIntoContainerMessage args)
    {
        if (LifeStage(cash.Owner) >= EntityLifeStage.MapInitialized && TryComp<StackComponent>(cash, out var stack))
            Normalize(cash, stack);
    }

    private void OnStackMapChanged(Entity<CashStackNormalizerComponent> cash, ref MapUidChangedEvent args)
    {
        // This directed event also reaches descendants of moved containers. The transform is still
        // being updated, so queue work rather than inspecting or modifying coordinates here.
        if (args.NewMapId is null || args.NewMapId == MapId.Nullspace)
            return;

        QueueOverflow(cash);
    }

    private void OnMetaFlagRemoveAttempt(Entity<CashStackNormalizerComponent> cash, ref MetaFlagRemoveAttemptEvent args)
    {
        if (cash.Comp.PendingAmount > 0 && cash.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    private void OnNormalizerRemoved(Entity<CashStackNormalizerComponent> cash, ref ComponentRemove args)
    {
        if (cash.Comp.PendingAmount <= 0)
            return;

        cash.Comp.PendingAmount = 0;
        _metadata.RemoveFlag(cash, MetaDataFlags.ExtraTransformEvents);
    }

    private static bool IsPhysicalCash(ProtoId<StackPrototype> type) => type == Credit || type == FakeCredit;

    private void Normalize(Entity<CashStackNormalizerComponent> cash, StackComponent stack)
    {
        if (!IsPhysicalCash(stack.StackTypeId))
            return;

        var maxCount = _stacks.GetMaxCount(stack);
        if (cash.Comp.PendingAmount == 0 && stack.Count <= maxCount)
            return;

        if (IsBeingDeleted(cash.Owner) || Transform(cash).MapID == MapId.Nullspace)
            return;

        if (cash.Comp.PendingAmount == 0)
        {
            cash.Comp.PendingAmount = stack.Count - maxCount;
            cash.Comp.PendingType = stack.StackTypeId;
            // Only oversized stacks need extra transform events, and only until their value is restored.
            _metadata.AddFlag(cash, MetaDataFlags.ExtraTransformEvents);
            _stacks.SetCount((cash.Owner, stack), maxCount);
        }

        QueueOverflow(cash);
    }

    private void QueueOverflow(Entity<CashStackNormalizerComponent> cash)
    {
        if (cash.Comp.PendingAmount <= 0 || cash.Comp.OverflowQueued)
            return;

        // Container fills may still be placing the source. Materialize its overflow only after placement.
        cash.Comp.OverflowQueued = true;
        QueueLocalEvent(new CashOverflowEvent(cash.Owner, cash.Comp));
    }

    private bool IsBeingDeleted(EntityUid uid)
    {
        // The entire containing hierarchy is scheduled for deletion with its parent.
        while (uid.IsValid())
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                return true;

            uid = Transform(uid).ParentUid;
        }

        return false;
    }

    private void OnCashOverflow(CashOverflowEvent args)
    {
        if (!TryComp<CashStackNormalizerComponent>(args.Source, out var cash) ||
            !ReferenceEquals(cash, args.Normalizer))
            return;

        cash.OverflowQueued = false;
        if (IsBeingDeleted(args.Source))
            return;

        if (cash.PendingAmount <= 0)
            return;

        var xform = Transform(args.Source);
        if (!_map.TryGetMap(xform.MapID, out var map))
            return;

        if (IsBeingDeleted(map.Value))
            return;

        // Never resolve saved coordinates: the source may have moved or its old map may be gone.
        var position = _transform.ToCoordinates(_transform.GetMapCoordinates(xform));
        if (!position.IsValid(EntityManager))
            return;

        _containers.TryGetContainingContainer(args.Source, out var container);
        var spawnedEntities = new List<EntityUid>();
        try
        {
            if (cash.PendingType == Credit && cash.PendingAmount > BankCertificateSystem.PhysicalCashLimit)
            {
                spawnedEntities.AddRange(_certificates.Issue(cash.PendingAmount, position));
                if (spawnedEntities.Count == 0)
                    return;
            }
            else
            {
                var remaining = cash.PendingAmount;
                var maxCount = _stacks.GetMaxCount(cash.PendingType);
                while (remaining > 0)
                {
                    var count = Math.Min(remaining, maxCount);
                    spawnedEntities.Add(_stacks.SpawnAtPosition(count, cash.PendingType, position));
                    remaining -= count;
                }
            }
        }
        catch (Exception exception)
        {
            foreach (var spawned in spawnedEntities)
                QueueDel(spawned);

            Log.Error($"Cash normalization for {args.Source} failed: {exception}");
            return;
        }

        // Consume once before placement, whose insert events may re-enter normalization.
        cash.PendingAmount = 0;
        _metadata.RemoveFlag(args.Source, MetaDataFlags.ExtraTransformEvents);
        foreach (var spawned in spawnedEntities)
        {
            if (container == null || IsBeingDeleted(container.Owner))
                continue;

            if (container.ID == StorageComponent.ContainerId && TryComp<StorageComponent>(container.Owner, out var storage))
            {
                if (_storage.CanInsert(container.Owner, spawned, out _, storage))
                    _storage.Insert(container.Owner, spawned, out _, storageComp: storage, playSound: false);
            }
            else if (_containers.CanInsert(spawned, container))
                _containers.Insert(spawned, container);
            // No room: preserve the value on the ground.
        }

        if (TryComp<StackComponent>(args.Source, out var stack))
            Normalize((args.Source, cash), stack);
    }

    private sealed class CashOverflowEvent(EntityUid source, CashStackNormalizerComponent normalizer) : EntityEventArgs
    {
        public readonly EntityUid Source = source;
        public readonly CashStackNormalizerComponent Normalizer = normalizer;
    }
}
