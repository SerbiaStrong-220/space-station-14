// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Content.Client.SS220.Audio;
using Content.Shared.SS220.Audio;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;
using ClientAudioSystem = Robust.Client.Audio.AudioSystem;

namespace Content.IntegrationTests.Tests.SS220.Audio;

public sealed class AcousticWorldTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: AcousticTestWall
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      wall:
        shape: !type:PhysShapeAabb
          bounds: "-0.5,-0.5,0.5,0.5"
        layer: [WallLayer]
  - type: SoundOcclusion
    occlusionPerMeter: 32

- type: entity
  id: AcousticTestDoor
  parent: AcousticTestWall
  components:
  - type: Fixtures
    fixtures:
      wall:
        shape: !type:PhysShapeAabb
          bounds: "-0.5,-0.5,0.5,0.5"
        layer: [AirlockLayer]
  - type: SoundOcclusion
    occlusionPerMeter: 16
""";

    [Test]
    public async Task OneHundredStreamsRespectBudgetAndDoorChangesDoNotLeakReverb()
    {
        await Client.WaitAssertion(() =>
        {
            var maps = Client.System<SharedMapSystem>();
            var mapUid = maps.CreateMap(out var mapId);
            var grid = Client.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
            var definitions = Client.ResolveDependency<ITileDefinitionManager>();
            var tile = new Tile(definitions["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -6; x <= 6; x++)
            for (var y = -6; y <= 6; y++)
                tiles.Add((new Vector2i(x, y), tile));
            maps.SetTiles(grid, tiles);

            EntityUid Spawn(string prototype, int x, int y) => CEntMan.SpawnEntity(prototype,
                new EntityCoordinates(grid.Owner, x + 0.5f, y + 0.5f));
            for (var x = -6; x <= 6; x++)
            for (var y = -6; y <= 6; y++)
            {
                if (x == -6 || x == 6 || y == -6 || y == 6 || x == 0 && y != 0)
                    Spawn("AcousticTestWall", x, y);
            }

            var door = Spawn("AcousticTestDoor", 0, 0);
            var physics = Client.System<SharedPhysicsSystem>();
            physics.SetCanCollide(door, false);
            var listenerUid = Spawn(null, -2, 0);
            var listenerPosition = new MapCoordinates(-1.5f, 0.5f, mapId);
            var system = Client.System<SoundOcclusionSystem>();
            var audio = Client.System<ClientAudioSystem>();
            var streams = new List<(EntityUid Emitter, EntityUid Audio, AudioComponent Component)>();
            for (var i = 0; i < 100; i++)
            {
                var emitter = Spawn(null, i == 0 ? 2 : -4 + i % 3, i == 0 ? 0 : i % 7 - 3);
                var stream = audio.PlayEntity(new SoundPathSpecifier("/Audio/Effects/beep1.ogg"), Filter.Local(), emitter, false,
                    AudioParams.Default.WithLoop(true).WithMaxDistance(15f));
                Assert.That(stream, Is.Not.Null);
                streams.Add((emitter, stream.Value.Entity, stream.Value.Component));
            }

            var started = Stopwatch.GetTimestamp();
            for (var frame = 0; frame < 100; frame++)
            {
                system.UpdateAcoustics(listenerUid, listenerPosition);
                var state = CEntMan.GetComponent<AcousticListenerComponent>(listenerUid);
                Assert.That(state.LastRayCount, Is.LessThanOrEqualTo(SoundOcclusionSystem.RayBudgetPerFrame));
                Assert.That(state.LastNodeVisits, Is.LessThanOrEqualTo(SoundOcclusionSystem.NodeBudgetPerFrame));
            }
            TestContext.Out.WriteLine($"100 active audio streams, cold geometry + 100 updates: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2} ms");

            var listener = CEntMan.GetComponent<AcousticListenerComponent>(listenerUid);
            Assert.That(listener.Environment, Is.EqualTo(AcousticEnvironment.Room));
            Assert.That(listener.Auxiliary, Is.Not.Null);
            foreach (var stream in streams)
            {
                Assert.That(CEntMan.HasComponent<AcousticSourceComponent>(stream.Emitter), Is.True);
                Assert.That(stream.Component.Auxiliary, Is.EqualTo(listener.Auxiliary));
            }

            var delta = new Vector2(4f, 0f);
            Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, streams[0].Emitter), Is.EqualTo(0f).Within(0.001f));
            physics.SetCanCollide(door, true);
            // Physics shapes include a collision skin, so the real collider is slightly wider than its YAML bounds.
            var material = CEntMan.GetComponent<SoundOcclusionComponent>(door);
            var closedOcclusion = physics.GetWorldAABB(door).Width * material.OcclusionPerMeter;
            // The stale open-door field must be rejected even before its incremental rebuild.
            Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, streams[0].Emitter), Is.EqualTo(closedOcclusion).Within(0.001f));
            for (var frame = 0; frame < 100; frame++)
                system.UpdateAcoustics(listenerUid, listenerPosition);
            Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, streams[0].Emitter), Is.EqualTo(closedOcclusion).Within(0.001f));
            Assert.That(streams[0].Component.Auxiliary, Is.Null, "The wet send must not bypass the closed door.");
            Assert.That(streams[1].Component.Auxiliary, Is.EqualTo(listener.Auxiliary));

            var geometry = CEntMan.GetComponent<AcousticGridComponent>(grid.Owner);
            var transforms = Client.System<SharedTransformSystem>();
            var foreign = Client.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
            maps.SetTiles(foreign, [(Vector2i.Zero, tile)]);
            transforms.SetLocalPosition(foreign.Owner, new Vector2(40f, 0f));
            var revision = geometry.Revision;
            transforms.SetLocalPosition(foreign.Owner, new Vector2(20f, 0f));
            Assert.That(geometry.Revision, Is.GreaterThan(revision), "An uncached moving grid must invalidate nearby geometry.");

            revision = geometry.Revision;
            transforms.SetLocalPosition(grid.Owner, Vector2.UnitY);
            Assert.That(geometry.Revision, Is.EqualTo(revision + 1), "A cached grid must be handled once, not by both move handlers.");

            foreach (var stream in streams)
                audio.Stop(stream.Audio);
            maps.DeleteMap(mapId);
        });
    }
}
