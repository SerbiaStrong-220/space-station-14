// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Item;
using Content.Shared.SS220.Storage.Components;
using Content.Shared.SS220.Storage.Events;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Storage.Systems;

/// <summary>
/// Adds a fill-once, extract-only lifetime to ordinary storage. Initial item shapes define the grid;
/// extracting the last item seals the empty container and switches its appearance to the used state.
/// </summary>
/// <remarks>
/// Without <see cref="StorageComponent"/> the modifier is inert: it neither creates storage nor fills it.
/// Appearance and a storage UI are optional. Initial filling and lifetime transitions are server-authoritative.
/// </remarks>
public sealed partial class SingleUseStorageSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private INetManager _net = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SingleUseStorageComponent, MapInitEvent>(OnMapInit, after: new[] { typeof(SharedStorageSystem) });
        SubscribeLocalEvent<SingleUseStorageComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<SingleUseStorageComponent, StorageInsertAttemptEvent>(OnStorageInsertAttempt);
        SubscribeLocalEvent<SingleUseStorageComponent, EntRemovedFromContainerMessage>(OnRemoved,
            after: new[] { typeof(SharedStorageSystem) });
        SubscribeLocalEvent<SingleUseStorageComponent, StorageInteractAttemptEvent>(OnInteract);
    }

    /// <summary>
    /// Starts automatic filling only when the entity also supplies ordinary storage. Failed configured fills
    /// remain errors; an isolated modifier has no target container and is a valid no-op.
    /// </summary>
    private void OnMapInit(Entity<SingleUseStorageComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.Filled || !HasComp<StorageComponent>(ent))
            return;

        if (!TryInitializeContents(ent))
            Log.Error($"Could not initialize single-use storage {ToPrettyString(ent)}.");
    }

    /// <summary>
    /// Performs the initial fill using the configured prototypes, preserving each item's complete shape
    /// and allocating no extra grid cells. Initial items are inserted separately, without merging stacks.
    /// </summary>
    /// <param name="ent">An initialized storage entity whose single-use fill has not succeeded yet.</param>
    /// <returns>
    /// False on a client, for missing or occupied storage, an already filled/used entity,
    /// invalid item contents, or rejected insertion. True only after the entire initial fill succeeds.
    /// </returns>
    /// <remarks>
    /// Standard storage/container insertion checks, including <see cref="StorageInsertAttemptEvent"/>, still apply.
    /// On failure newly spawned items are deleted and the original grid is restored; a corrected fill can be retried.
    /// A successful empty fill immediately raises <see cref="SingleUseStorageUseAttemptEvent"/>.
    /// Do not combine this initializer with another component that independently fills the same container.
    /// </remarks>
    private bool TryInitializeContents(Entity<SingleUseStorageComponent> ent)
    {
        if (!_net.IsServer || ent.Comp.Filled || ent.Comp.Used)
            return false;

        if (!TryComp<StorageComponent>(ent, out var storage))
            return false;

        if (storage.Container.ContainedEntities.Count != 0)
            return false;

        var items = new List<Entity<ItemComponent>>();
        var locations = new List<ItemStorageLocation>();
        var spawned = new List<EntityUid>();
        var grid = new List<Box2i>();
        var oldGrid = storage.Grid;
        var offset = 0;
        foreach (var prototype in ent.Comp.Contents)
        {
            var item = Spawn(prototype, Transform(ent).Coordinates);
            spawned.Add(item);
            if (!TryComp<ItemComponent>(item, out var itemComp))
                break;

            var shape = _item.GetItemShape(itemComp);
            if (shape.Count == 0)
                break;

            var left = int.MaxValue;
            var bottom = int.MaxValue;
            var right = int.MinValue;
            foreach (var box in shape)
            {
                left = Math.Min(left, box.Left);
                bottom = Math.Min(bottom, box.Bottom);
                right = Math.Max(right, box.Right);
            }

            var translation = new Vector2i(offset - left, -bottom);
            foreach (var box in shape)
                grid.Add(box.Translated(translation));

            items.Add((item, itemComp));
            locations.Add(new ItemStorageLocation(Angle.Zero, translation));
            offset += right - left + 2;
        }

        if (items.Count == ent.Comp.Contents.Count && _storage.TrySetGrid((ent, storage), grid))
        {
            for (var i = 0; i < items.Count; i++)
            {
                ent.Comp.InitializingItem = items[i].Owner;
                var inserted = _storage.InsertAt((ent, storage), (items[i].Owner, items[i].Comp),
                    locations[i], out _, playSound: false, stackAutomatically: false);
                ent.Comp.InitializingItem = null;
                if (!inserted)
                    break;
            }
        }

        if (items.Count != ent.Comp.Contents.Count || storage.Container.ContainedEntities.Count != items.Count)
        {
            foreach (var item in spawned)
                Del(item);

            if (!_storage.TrySetGrid((ent, storage), oldGrid))
                Log.Error($"Could not restore the original grid of single-use storage {ToPrettyString(ent)}.");

            return false;
        }

        ent.Comp.Filled = true;
        Dirty(ent);
        Dirty(ent.Owner, storage);
        _storage.UpdateAppearance((ent, storage, null));
        if (items.Count == 0)
            TryUse(ent, storage);

        return true;
    }

    /// <summary>
    /// Guards raw container insertion into storagebase, allowing only the item currently authorized by the
    /// initial-fill routine. Auxiliary containers on the same entity remain independent.
    /// </summary>
    private void OnInsertAttempt(Entity<SingleUseStorageComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId &&
            (ent.Comp.Filled || ent.Comp.InitializingItem != args.EntityUid))
            args.Cancel();
    }

    /// <summary>
    /// Guards higher-level storage checks and insertion, including merges into existing stacks that need not
    /// raise a new container insertion event. The same initial-item authorization applies to both paths.
    /// </summary>
    private void OnStorageInsertAttempt(Entity<SingleUseStorageComponent> ent, ref StorageInsertAttemptEvent args)
    {
        if (ent.Comp.Filled || ent.Comp.InitializingItem != args.Item)
            args.Cancelled = true;
    }

    /// <summary>
    /// Prevents opening used storage even though its Storage component remains attached for normal entity lifecycle.
    /// </summary>
    private void OnInteract(Entity<SingleUseStorageComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (ent.Comp.Used)
            args.Cancelled = true;
    }

    /// <summary>
    /// Finalizes only the last removal from the primary storage container, after its item bookkeeping is updated.
    /// Other containers and removal during entity destruction do not consume the single-use lifetime.
    /// </summary>
    private void OnRemoved(Entity<SingleUseStorageComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_net.IsServer || !ent.Comp.Filled || ent.Comp.Used || TerminatingOrDeleted(ent))
            return;

        if (args.Container.ID != StorageComponent.ContainerId)
            return;

        if (!TryComp<StorageComponent>(ent, out var storage))
            return;

        if (storage.Container.ContainedEntities.Count != 0)
            return;

        TryUse(ent, storage);
    }

    /// <summary>
    /// Raises the completion veto before clearing the grid, closing the UI and publishing the used appearance.
    /// A veto preserves the unconsumed state but never re-enables insertion into an already filled container.
    /// </summary>
    private void TryUse(Entity<SingleUseStorageComponent> ent, StorageComponent storage)
    {
        var attempt = new SingleUseStorageUseAttemptEvent();
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        if (!_storage.TrySetGrid((ent, storage), []))
        {
            Log.Error($"Could not clear the grid of single-use storage {ToPrettyString(ent)}.");
            return;
        }

        ent.Comp.Used = true;
        Dirty(ent);
        _appearance.SetData(ent, SingleUseStorageVisuals.Used, true);
        _ui.CloseUi(ent.Owner, StorageComponent.StorageUiKey.Key);
    }
}
