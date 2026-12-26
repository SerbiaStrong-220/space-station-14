// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.SS220.StationRandomSpawn.Systems;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.SS220.StationRandomSpawn;

/// <summary>
/// Exercises station ownership and physical placement using self-contained floor and obstacle fixtures.
/// </summary>
[TestOf(typeof(StationRandomSpawnSystem))]
public sealed class StationRandomSpawnSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestStationRandomSpawnItem220
  components:
  - type: Item
    size: Tiny

- type: entity
  id: TestStationRandomSpawnMachine220
  components:
  - type: Physics
    bodyType: static
  - type: Fixtures
    fixtures:
      body:
        shape:
          !type:PhysShapeAabb
          bounds: "-0.49,-0.49,0.49,0.49"
        hard: true
        layer:
        - MachineLayer

- type: entity
  id: TestStationRandomSpawnWall220
  parent: TestStationRandomSpawnMachine220
  components:
  - type: Fixtures
    fixtures:
      body:
        shape:
          !type:PhysShapeAabb
          bounds: "-0.49,-0.49,0.49,0.49"
        hard: true
        layer:
        - WallLayer
""";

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
            SEntMan.SpawnEntity("TestStationRandomSpawnWall220", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
            SEntMan.SpawnEntity("TestStationRandomSpawnMachine220", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));

            // Other grids share the map, but do not belong to the requested station.
            var centcomm = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(centcomm);
            stations.AddGridToStation(centcomm, map.Grid.Owner);
            var trade = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(trade);
            var tradeGrid = mapManager.CreateGridEntity(map.MapId);
            maps.SetTile(tradeGrid, Vector2i.Zero, map.Tile.Tile);
            stations.AddGridToStation(trade, tradeGrid.Owner);
            Assert.That(randomSpawn.TrySpawnOnStation(centcomm, "TestStationRandomSpawnItem220", out _), Is.False);
            Assert.That(randomSpawn.TrySpawnOnStation(trade, "TestStationRandomSpawnItem220", out _), Is.False);

            Assert.That(randomSpawn.TryGetSpawnTiles(station, out var candidates), Is.True);
            for (var i = 0; i < 32; i++)
            {
                EntityUid? spawned;
                var success = i % 2 == 0
                    ? randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", out spawned)
                    : randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", candidates, out spawned);
                Assert.That(success, Is.True);
                var xform = SEntMan.GetComponent<TransformComponent>(spawned!.Value);
                Assert.That(xform.GridUid, Is.EqualTo(grid.Owner));
                Assert.That(xform.Coordinates.Position.X, Is.EqualTo(2.5f));
                Assert.That(xform.Coordinates.Position.Y, Is.EqualTo(0.5f));
                SEntMan.DeleteEntity(spawned.Value);
            }

            var blocker = SEntMan.SpawnEntity("TestStationRandomSpawnMachine220", new EntityCoordinates(grid.Owner, 2.5f, 0.5f));
            Assert.That(randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", out var absent), Is.False);
            Assert.That(absent, Is.Null);
            Assert.That(randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", candidates, out _), Is.False,
                "Prepared candidates must observe obstacles added after collection.");

            SEntMan.DeleteEntity(blocker);
            Assert.That(randomSpawn.TryGetSpawnTiles(station, out candidates), Is.True);
            maps.SetTile(grid, new Vector2i(2, 0), Tile.Empty);
            Assert.That(randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", candidates, out _), Is.False,
                "A prepared floor tile must not remain usable after becoming space.");

            maps.SetTile(grid, new Vector2i(2, 0), map.Tile.Tile);
            Assert.That(randomSpawn.TryGetSpawnTiles(station, out candidates), Is.True);
            stations.RemoveGridFromStation(station, grid.Owner);
            Assert.That(randomSpawn.TrySpawnOnStation(station, "TestStationRandomSpawnItem220", candidates, out _), Is.False,
                "Prepared candidates must not allow spawning on a grid removed from the station.");
        });
    }
}
