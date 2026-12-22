// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Item;
using Content.Shared.SS220.Storage.Components;
using Content.Shared.SS220.Storage.Events;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Storage.Systems;

public sealed partial class SingleUseStorageSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private INetManager _net = default!;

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

    private void OnMapInit(Entity<SingleUseStorageComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.Filled)
            return;

        if (!TryInitializeContents(ent))
            Log.Error($"Could not initialize single-use storage {ToPrettyString(ent)}.");
    }

    /// <summary>
    /// Fills empty storage once, deriving its exact grid from the spawned items' shapes.
    /// Normal container checks apply; failed filling removes newly spawned contents.
    /// </summary>
    public bool TryInitializeContents(Entity<SingleUseStorageComponent> ent)
    {
        if (!_net.IsServer || ent.Comp.Filled || ent.Comp.Used ||
            !TryComp<StorageComponent>(ent, out var storage) || storage.Container.ContainedEntities.Count != 0)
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

            _storage.TrySetGrid((ent, storage), oldGrid);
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

    private void OnInsertAttempt(Entity<SingleUseStorageComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId &&
            (ent.Comp.Filled || ent.Comp.InitializingItem != args.EntityUid))
            args.Cancel();
    }

    private void OnStorageInsertAttempt(Entity<SingleUseStorageComponent> ent, ref StorageInsertAttemptEvent args)
    {
        if (ent.Comp.Filled || ent.Comp.InitializingItem != args.Item)
            args.Cancelled = true;
    }

    private void OnInteract(Entity<SingleUseStorageComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (ent.Comp.Used)
            args.Cancelled = true;
    }

    private void OnRemoved(Entity<SingleUseStorageComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_net.IsServer && ent.Comp.Filled && !ent.Comp.Used &&
            args.Container.ID == StorageComponent.ContainerId && TryComp<StorageComponent>(ent, out var storage) &&
            storage.Container.ContainedEntities.Count == 0 && !TerminatingOrDeleted(ent))
            TryUse(ent, storage);
    }

    private void TryUse(Entity<SingleUseStorageComponent> ent, StorageComponent storage)
    {
        var attempt = new SingleUseStorageUseAttemptEvent();
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        ent.Comp.Used = true;
        _storage.TrySetGrid((ent, storage), new List<Box2i>());
        Dirty(ent);
        Dirty(ent.Owner, storage);
        _appearance.SetData(ent, SingleUseStorageVisuals.Used, true);
        _ui.CloseUi(ent.Owner, StorageComponent.StorageUiKey.Key);
    }
}
