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

    private static readonly ProtoId<StackPrototype> Credit = "Credit";
    private static readonly ProtoId<StackPrototype> FakeCredit = "FakeCredit";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CashStackNormalizerComponent, MapInitEvent>(OnStackMapInit);
        SubscribeLocalEvent<CashStackNormalizerComponent, EntParentChangedMessage>(OnStackParentChanged);
        SubscribeLocalEvent<CashStackNormalizerComponent, EntGotInsertedIntoContainerMessage>(OnStackInserted);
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
            Normalize((cash, stack));
    }

    private void OnStackParentChanged(Entity<CashStackNormalizerComponent> cash, ref EntParentChangedMessage args)
    {
        // Insert events run once the container registration and storage layout are finished.
        if (LifeStage(cash.Owner) < EntityLifeStage.MapInitialized || _containers.IsEntityInContainer(cash.Owner))
            return;

        if (TryComp<StackComponent>(cash, out var stack))
            Normalize((cash, stack));
    }

    private void OnStackInserted(Entity<CashStackNormalizerComponent> cash, ref EntGotInsertedIntoContainerMessage args)
    {
        if (LifeStage(cash.Owner) >= EntityLifeStage.MapInitialized && TryComp<StackComponent>(cash, out var stack))
            Normalize((cash, stack));
    }

    private static bool IsPhysicalCash(ProtoId<StackPrototype> type) => type == Credit || type == FakeCredit;

    private void Normalize(Entity<StackComponent> stack)
    {
        var type = stack.Comp.StackTypeId;
        if (!IsPhysicalCash(type))
            return;

        var maxCount = _stacks.GetMaxCount(stack.Comp);
        if (stack.Comp.Count <= maxCount || TerminatingOrDeleted(stack.Owner))
            return;

        var xform = Transform(stack.Owner);
        if (xform.MapID == MapId.Nullspace)
            return;

        var overflow = stack.Comp.Count - maxCount;
        var position = _transform.GetMapCoordinates(xform);
        _stacks.SetCount(stack.AsNullable(), maxCount);

        // The entity may be spawned by a container fill; wait until placement is complete.
        // The original amount is captured before clamping, so no credits are lost.
        QueueLocalEvent(new CashOverflowEvent(stack.Owner, type, overflow, position));
    }

    private void OnCashOverflow(CashOverflowEvent args)
    {
        var position = _transform.ToCoordinates(args.Position);
        BaseContainer? container = null;
        if (!TerminatingOrDeleted(args.Source))
        {
            var xform = Transform(args.Source);
            if (xform.MapID != MapId.Nullspace)
                position = _transform.ToCoordinates(_transform.GetMapCoordinates(xform));

            _containers.TryGetContainingContainer(args.Source, out container);
        }

        if (!position.IsValid(EntityManager))
            return; // The source map has been removed.

        // Old saved maps or custom over-sized real cash must not produce thousands of entities.
        var spawnedEntities = args.StackType == Credit && args.Amount > BankCertificateSystem.PhysicalCashLimit
            ? _certificates.Issue(args.Amount, position)
            : _stacks.SpawnMultipleAtPosition(args.StackType, args.Amount, position);
        foreach (var spawned in spawnedEntities)
        {
            if (container == null || TerminatingOrDeleted(container.Owner))
                continue;

            if (container.ID == StorageComponent.ContainerId && TryComp<StorageComponent>(container.Owner, out var storage))
            {
                // The native storage system can merge partial stacks and checks the actual slot layout.
                if (_storage.CanInsert(container.Owner, spawned, out _, storage))
                    _storage.Insert(container.Owner, spawned, out _, storageComp: storage, playSound: false);
            }
            else if (_containers.CanInsert(spawned, container))
                _containers.Insert(spawned, container);
            // No room: the spawned cash remains at the destination instead of being deleted.
        }
    }

    private sealed class CashOverflowEvent(EntityUid source, ProtoId<StackPrototype> stackType, int amount, MapCoordinates position) : EntityEventArgs
    {
        public readonly EntityUid Source = source;
        public readonly ProtoId<StackPrototype> StackType = stackType;
        public readonly int Amount = amount;
        public readonly MapCoordinates Position = position;
    }
}
