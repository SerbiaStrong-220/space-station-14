// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Item;
using Content.Shared.SS220.Storage.Components;
using Content.Shared.SS220.Storage.Systems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Content.Server.SS220.StationRandomSpawn.Systems;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Station.Components;

namespace Content.IntegrationTests.Tests.SS220.Storage;

[TestOf(typeof(SingleUseStorageSystem))]
public sealed class SingleUseStorageSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestSingleUseTinyItem220
  components:
  - type: Item
    size: Tiny

- type: entity
  id: TestSingleUseSquareItem220
  components:
  - type: Item
    size: Small
    shape:
    - 0,0,1,1

- type: entity
  id: TestSingleUseOffsetItem220
  components:
  - type: Item
    size: Small
    shape:
    - 2,3,2,5
    - 3,3,3,3

- type: entity
  id: TestSingleUseNegativeItem220
  components:
  - type: Item
    size: Small
    shape:
    - -2,-3,-2,-1
    - -1,-3,-1,-3

- type: entity
  id: TestSingleUseStackItem220
  parent: TestSingleUseSquareItem220
  components:
  - type: Stack
    stackType: Steel
    count: 1

- type: entity
  id: TestSingleUseEmptyShapeItem220
  components:
  - type: Item
    shape: []

- type: entity
  id: TestSingleUseNonItem220

- type: entity
  id: TestSingleUseEmptyStorage220
  components:
  - type: Storage
    maxItemSize: Ginormous
    grid:
    - 0,0,7,7
  - type: SingleUseStorage
  - type: Appearance

- type: entity
  id: TestSingleUseSingleStorage220
  parent: TestSingleUseEmptyStorage220
  components:
  - type: SingleUseStorage
    contents:
    - TestSingleUseSquareItem220

- type: entity
  id: TestSingleUseMultipleStorage220
  parent: TestSingleUseEmptyStorage220
  components:
  - type: SingleUseStorage
    contents:
    - TestSingleUseOffsetItem220
    - TestSingleUseNegativeItem220
    - TestSingleUseTinyItem220

- type: entity
  id: TestSingleUseStackStorage220
  parent: TestSingleUseEmptyStorage220
  components:
  - type: SingleUseStorage
    contents:
    - TestSingleUseStackItem220
    - TestSingleUseStackItem220

- type: entity
  id: TestSingleUseTinyStorage220
  parent: TestSingleUseEmptyStorage220
  components:
  - type: Storage
    maxItemSize: Tiny

- type: entity
  id: TestSingleUseNoAppearanceStorage220
  components:
  - type: Storage
    maxItemSize: Ginormous
  - type: SingleUseStorage
    contents:
    - TestSingleUseTinyItem220
""";

    /// <summary>
    /// The same lifecycle contract applies to every concrete SingleUseStorage prototype,
    /// including future content. Minimal prototypes exercise empty, irregular, multi-item and stack contents.
    /// </summary>
    [Test]
    public async Task AllPrototypesFollowSingleUseStorageContract()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var prototypes = Pair.GetPrototypesWithComponent<SingleUseStorageComponent>(ignoreTestPrototypes: false);
            Assert.That(prototypes, Is.Not.Empty);
            foreach (var (prototype, _) in prototypes)
            {
                var box = SEntMan.SpawnEntity(prototype.ID, map.GridCoords);
                var single = SEntMan.GetComponent<SingleUseStorageComponent>(box);
                var storage = SEntMan.GetComponent<StorageComponent>(box);
                var items = storage.Container.ContainedEntities.ToArray();
                Assert.That(single.Filled, Is.True, prototype.ID);
                Assert.That(single.InitializingItem, Is.Null, prototype.ID);
                Assert.That(items.Length, Is.EqualTo(single.Contents.Count), prototype.ID);
                Assert.That(items.Select(x => SEntMan.GetComponent<MetaDataComponent>(x).EntityPrototype!.ID),
                    Is.EquivalentTo(single.Contents.Select(x => x.Id)), prototype.ID);
                AssertExactGrid(box, storage);
                Assert.That(SEntMan.System<SingleUseStorageSystem>().TryInitializeContents((box, single)), Is.False);
                Assert.That(storage.Container.ContainedEntities, Is.EquivalentTo(items));

                var probe = SEntMan.SpawnEntity("TestSingleUseSquareItem220", map.GridCoords);
                AssertCannotInsert(box, storage, probe);
                var containers = SEntMan.System<SharedContainerSystem>();
                for (var i = 0; i < items.Length; i++)
                {
                    Assert.That(single.Used, Is.False, prototype.ID);
                    AssertInteraction(box, false);
                    var copy = SEntMan.SpawnEntity(SEntMan.GetComponent<MetaDataComponent>(items[i]).EntityPrototype!.ID,
                        map.GridCoords);
                    var count = SEntMan.TryGetComponent<StackComponent>(items[i], out var stack) ? stack.Count : 0;
                    AssertCannotInsert(box, storage, copy);
                    if (stack != null)
                        Assert.That(stack.Count, Is.EqualTo(count), "Rejected insertion must not merge stacks.");

                    Assert.That(containers.Remove(items[i], storage.Container), Is.True);
                    Assert.That(SEntMan.Deleted(items[i]), Is.False, "Extraction must preserve the original item.");
                    AssertCannotInsert(box, storage, items[i]);
                    Assert.That(single.Used, Is.EqualTo(i == items.Length - 1), prototype.ID);
                    SEntMan.DeleteEntity(copy);
                }

                Assert.That(single.Used, Is.True, prototype.ID);
                Assert.That(storage.Grid, Is.Empty, prototype.ID);
                Assert.That(storage.Container.ContainedEntities, Is.Empty, prototype.ID);
                Assert.That(storage.StoredItems, Is.Empty, prototype.ID);
                AssertCannotInsert(box, storage, probe);
                AssertInteraction(box, true);
                Assert.That(SEntMan.System<SingleUseStorageSystem>().TryInitializeContents((box, single)), Is.False);
                if (SEntMan.HasComponent<AppearanceComponent>(box))
                {
                    Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(box,
                        SingleUseStorageVisuals.Used, out var used), Is.True, prototype.ID);
                    Assert.That(used, Is.True, prototype.ID);
                }

                SEntMan.DeleteEntity(probe);
                foreach (var item in items)
                    SEntMan.DeleteEntity(item);
                SEntMan.DeleteEntity(box);
            }
        });
    }

    [TestCase("TestSingleUseNonItem220")]
    [TestCase("TestSingleUseEmptyShapeItem220")]
    [TestCase("TestSingleUseSquareItem220")]
    public async Task FailedInitializationIsAtomic(string rejectedPrototype)
    {
        var map = await Pair.CreateTestMap(false);
        await Server.WaitAssertion(() =>
        {
            var box = SEntMan.SpawnEntity("TestSingleUseTinyStorage220", map.GridCoords);
            var single = SEntMan.GetComponent<SingleUseStorageComponent>(box);
            var storage = SEntMan.GetComponent<StorageComponent>(box);
            var initialGrid = storage.Grid.ToArray();
            var initialEntities = SEntMan.GetEntities().ToHashSet();
            single.Contents = new List<EntProtoId> { "TestSingleUseTinyItem220", rejectedPrototype };
            Assert.That(SEntMan.System<SingleUseStorageSystem>().TryInitializeContents((box, single)), Is.False);
            Assert.That(single.Filled, Is.False);
            Assert.That(single.Used, Is.False);
            Assert.That(single.InitializingItem, Is.Null);
            Assert.That(storage.Grid, Is.EqualTo(initialGrid));
            Assert.That(storage.Container.ContainedEntities, Is.Empty);
            Assert.That(storage.StoredItems, Is.Empty);
            Assert.That(SEntMan.GetEntities(), Is.EquivalentTo(initialEntities), "Failed filling leaked spawned entities.");

            // Rollback must leave the storage usable for a corrected initial configuration.
            single.Contents = new List<EntProtoId> { "TestSingleUseTinyItem220" };
            Assert.That(SEntMan.System<SingleUseStorageSystem>().TryInitializeContents((box, single)), Is.True);
            AssertExactGrid(box, storage);
            Assert.That(storage.Container.ContainedEntities, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task InsertionIsForbiddenBeforeInitializationAndIntoVacatedSlots()
    {
        var map = await Pair.CreateTestMap(false);
        await Server.WaitAssertion(() =>
        {
            var box = SEntMan.SpawnEntity("TestSingleUseMultipleStorage220", map.GridCoords);
            var single = SEntMan.GetComponent<SingleUseStorageComponent>(box);
            var storage = SEntMan.GetComponent<StorageComponent>(box);
            var square = SEntMan.SpawnEntity("TestSingleUseSquareItem220", map.GridCoords);
            Assert.That(single.Filled, Is.False);
            AssertCannotInsert(box, storage, square);
            Assert.That(SEntMan.System<SingleUseStorageSystem>().TryInitializeContents((box, single)), Is.True);

            var first = storage.Container.ContainedEntities[0];
            Assert.That(SEntMan.System<SharedContainerSystem>().Remove(first, storage.Container), Is.True);
            Assert.That(single.Used, Is.False);
            // Equal area and size do not make a square fit into an L-shaped slot.
            Assert.That(SEntMan.System<SharedStorageSystem>().ItemFitsInGridLocation(
                (square, SEntMan.GetComponent<ItemComponent>(square)), (box, storage),
                new ItemStorageLocation(Angle.Zero, Vector2i.Zero)), Is.False);
            AssertCannotInsert(box, storage, square);
            AssertCannotInsert(box, storage, first);
        });
    }

    [Test]
    public async Task OtherContainersDoNotAffectStorageLifetime()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var box = SEntMan.SpawnEntity("TestSingleUseSingleStorage220", map.GridCoords);
            var single = SEntMan.GetComponent<SingleUseStorageComponent>(box);
            var storage = SEntMan.GetComponent<StorageComponent>(box);
            var containers = SEntMan.System<SharedContainerSystem>();
            var other = containers.EnsureContainer<Container>(box, "other");
            var item = SEntMan.SpawnEntity("TestSingleUseTinyItem220", map.GridCoords);
            Assert.That(containers.Insert(item, other), Is.True);
            Assert.That(containers.Remove(item, other), Is.True);
            Assert.That(single.Used, Is.False);
            Assert.That(containers.Insert(item, other), Is.True);
            Assert.That(containers.Remove(storage.Container.ContainedEntities.Single(), storage.Container), Is.True);
            Assert.That(single.Used, Is.True);
            Assert.That(other.ContainedEntities, Does.Contain(item));
            Assert.That(containers.Remove(item, other), Is.True);
        });
    }

    private void AssertCannotInsert(EntityUid box, StorageComponent storage, EntityUid item)
    {
        var system = SEntMan.System<SharedStorageSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var previousItems = storage.StoredItems.ToArray();
        Assert.That(system.CanInsert(box, item, out _), Is.False);
        Assert.That(system.Insert(box, item, out _, playSound: false), Is.False);
        Assert.That(system.InsertAt((box, storage), (item, SEntMan.GetComponent<ItemComponent>(item)),
            new ItemStorageLocation(Angle.Zero, Vector2i.Zero), out _, playSound: false), Is.False);
        Assert.That(containers.CanInsert(item, storage.Container), Is.False);
        Assert.That(containers.Insert(item, storage.Container), Is.False);
        Assert.That(storage.StoredItems, Is.EquivalentTo(previousItems));
    }

    private void AssertExactGrid(EntityUid box, StorageComponent storage)
    {
        var occupied = new HashSet<Vector2i>();
        foreach (var item in storage.Container.ContainedEntities)
        {
            var shape = SEntMan.System<SharedItemSystem>().GetAdjustedItemShape(
                (item, SEntMan.GetComponent<ItemComponent>(item)), storage.StoredItems[item]);
            var cells = GetCells(shape);
            Assert.That(occupied.Overlaps(cells), Is.False, "Initial items overlap.");
            occupied.UnionWith(cells);
        }

        Assert.That(GetCells(storage.Grid), Is.EquivalentTo(occupied),
            $"Storage {box} has missing or excess cells relative to its actual contents.");
    }

    private void AssertInteraction(EntityUid box, bool cancelled)
    {
        var attempt = new StorageInteractAttemptEvent(box, true);
        SEntMan.EventBus.RaiseLocalEvent(box, ref attempt);
        Assert.That(attempt.Cancelled, Is.EqualTo(cancelled));
    }

    private static HashSet<Vector2i> GetCells(IReadOnlyList<Box2i> shape)
    {
        var cells = new HashSet<Vector2i>();
        foreach (var rect in shape)
        {
            for (var x = rect.Left; x <= rect.Right; x++)
                for (var y = rect.Bottom; y <= rect.Top; y++)
                    cells.Add(new Vector2i(x, y));
        }

        return cells;
    }

    [Test]
    public async Task RandomSpawnStaysOnStationAndAvoidsObstacles()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var stations = SEntMan.System<StationSystem>();
            var randomSpawn = SEntMan.System<StationRandomSpawnSystem>();
            var mapManager = Server.ResolveDependency<IMapManager>();
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<StationEventEligibleComponent>(station);
            var grid = mapManager.CreateGridEntity(map.MapId);
            stations.AddGridToStation(station, grid.Owner);
            for (var x = 0; x < 4; x++)
                maps.SetTile(grid, new Vector2i(x, 0), map.Tile.Tile);
            maps.SetTile(grid, new Vector2i(3, 0), Tile.Empty);
            SEntMan.SpawnEntity("TestSpawnWall220", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
            SEntMan.SpawnEntity("TestSpawnBlocker220", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));

            // Other grids share the map, but do not belong to the requested station.
            var centcomm = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(centcomm);
            stations.AddGridToStation(centcomm, map.Grid.Owner);
            var trade = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(trade);
            var tradeGrid = mapManager.CreateGridEntity(map.MapId);
            maps.SetTile(tradeGrid, Vector2i.Zero, map.Tile.Tile);
            stations.AddGridToStation(trade, tradeGrid.Owner);
            Assert.That(randomSpawn.TrySpawnOnStation(centcomm, "TestSingleUseItem220", out _), Is.False);
            Assert.That(randomSpawn.TrySpawnOnStation(trade, "TestSingleUseItem220", out _), Is.False);

            for (var i = 0; i < 32; i++)
            {
                Assert.That(randomSpawn.TrySpawnOnStation(station, "TestSingleUseItem220", out var spawned), Is.True);
                var xform = SEntMan.GetComponent<TransformComponent>(spawned!.Value);
                Assert.That(xform.GridUid, Is.EqualTo(grid.Owner));
                Assert.That(xform.Coordinates.Position.X, Is.EqualTo(2.5f));
                Assert.That(xform.Coordinates.Position.Y, Is.EqualTo(0.5f));
                SEntMan.DeleteEntity(spawned.Value);
            }

            SEntMan.SpawnEntity("TestSpawnBlocker220", new EntityCoordinates(grid.Owner, 2.5f, 0.5f));
            Assert.That(randomSpawn.TrySpawnOnStation(station, "TestSingleUseItem220", out var absent), Is.False);
            Assert.That(absent, Is.Null);
        });
    }
}
