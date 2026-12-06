// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Content.Client.SS220.Audio;
using Content.Client.UserInterface.Systems.Chat;
using Robust.Client.UserInterface;
using Content.Server.SS220.Audio;
using Content.Shared.Chat;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Ghost;
using Content.Shared.SS220.CCVars;
using Robust.Shared.Configuration;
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

- type: entity
  id: AcousticTestOpaqueDoor
  parent: AcousticTestDoor
  components:
  - type: Occluder
""";

    [TestCase(false)]
    [TestCase(true)]
    public async Task NearbyCornerDoesNotMuffleDoorOrWaitForFullGeometryRebuild(bool sourceIsDoor)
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
            {
                for (var y = -6; y <= 6; y++)
                    tiles.Add((new Vector2i(x, y), tile));
            }
            maps.SetTiles(grid, tiles);

            for (var x = -6; x <= 6; x++)
            {
                for (var y = -6; y <= 6; y++)
                {
                    if (x == -6 || x == 6 || y == -6 || y == 6 || x == 0 && y != 1)
                        SpawnOnGrid("AcousticTestWall", grid.Owner, x, y);
                }
            }

            var door = SpawnOnGrid("AcousticTestDoor", grid.Owner, 0, 1);
            var physics = Client.System<SharedPhysicsSystem>();
            physics.SetCanCollide(door, !sourceIsDoor);
            var listenerUid = SpawnOnGrid(null, grid.Owner, -3, 0);
            var emitter = SpawnOnGrid(sourceIsDoor ? "AcousticTestDoor" : null, grid.Owner, 2, 1);
            var listenerPosition = new MapCoordinates(-2.5f, 0.5f, mapId);
            var sourcePosition = new Vector2(2.5f, 1.5f);
            var delta = sourcePosition - listenerPosition.Position;
            var system = Client.System<SoundOcclusionSystem>();
            var audio = Client.System<ClientAudioSystem>();
            var stream = audio.PlayEntity(new SoundPathSpecifier("/Audio/Effects/beep1.ogg"), Filter.Local(), emitter, false,
                AudioParams.Default.WithLoop(true).WithMaxDistance(15f));
            Assert.That(stream, Is.Not.Null);
            try
            {
                for (var frame = 0; frame < 100; frame++)
                    system.UpdateAcoustics(listenerUid, listenerPosition);

                if (!sourceIsDoor)
                {
                    var closed = audio.GetOcclusion(listenerPosition, delta, delta.Length(), emitter);
                    Assert.That(closed, Is.InRange(0.3f, 1f), "A closed airlock should muffle sound without muting it.");
                    physics.SetCanCollide(door, false);
                    system.UpdateAcoustics(listenerUid, listenerPosition);
                }

                var occlusion = audio.GetOcclusion(listenerPosition, delta, delta.Length(), emitter);
                var listener = CEntMan.GetComponent<AcousticListenerComponent>(listenerUid);
                TestContext.Out.WriteLine($"Corner at {delta.Length():F2} tiles; door emitter={sourceIsDoor}; occlusion={occlusion:F4}; rays={listener.LastRayCount}; nodes={listener.LastNodeVisits}");
                Assert.That(occlusion, Is.LessThan(0.5f),
                    "An unobstructed one-tile detour must remain audible, including a collidable door's own sound and the first update after opening.");
                Assert.That(listener.LastRayCount, Is.LessThanOrEqualTo(SoundOcclusionSystem.RayBudgetPerFrame));
            }
            finally
            {
                audio.Stop(stream.Value.Entity);
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task SpeechAudibilityDistinguishesDoorsWallsCornersAndWhispers()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var mapUid = maps.CreateMap(out var mapId);
            var grid = Server.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
            var definitions = Server.ResolveDependency<ITileDefinitionManager>();
            var tile = new Tile(definitions["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -8; x <= 8; x++)
            {
                for (var y = -6; y <= 6; y++)
                    tiles.Add((new Vector2i(x, y), tile));
            }
            maps.SetTiles(grid, tiles);

            for (var x = -8; x <= 8; x++)
            {
                for (var y = -6; y <= 6; y++)
                {
                    if (x == -8 || x == 8 || y == -6 || y == 6 || x == 0 && y != 1)
                        SEntMan.SpawnEntity("AcousticTestWall", new EntityCoordinates(grid.Owner, x + 0.5f, y + 0.5f));
                }
            }

            var door = SEntMan.SpawnEntity("AcousticTestDoor", new EntityCoordinates(grid.Owner, 0.5f, 1.5f));
            var speaker = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, -2.5f, 0.5f));
            var listener = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, 2.5f, 1.5f));
            var speech = Server.System<SpeechAudibilitySystem>();
            var range = SharedChatSystem.VoiceRange * speech.RangeMultiplier;
            var physics = Server.System<SharedPhysicsSystem>();
            try
            {
                Assert.That(speech.CanHear(speaker, listener, range), Is.True,
                    "Nearby normal speech should still be intelligible through one ordinary airlock.");
                Assert.That(speech.CanHear(speaker, listener, SharedChatSystem.WhisperMuffledRange), Is.False,
                    "A whisper must not inherit the normal speaking range.");

                SEntMan.GetComponent<SoundOcclusionComponent>(door).OcclusionPerMeter = 64f;
                Assert.That(speech.CanHear(speaker, listener, range), Is.False,
                    "A heavily insulated barrier must stop readable local speech.");
                physics.SetCanCollide(door, false);
                Assert.That(speech.CanHear(speaker, listener, range), Is.True,
                    "Opening the passage must make speech audible around the corner immediately.");
                Assert.That(speech.CanHear(speaker, listener, 4f), Is.False);
                Assert.That(speech.CanHear(speaker, speaker, 1f), Is.True);

                SEntMan.EnsureComponent<GhostHearingComponent>(listener);
                Assert.That(speech.CanHear(speaker, listener, 1f), Is.True, "Ghost hearing must be preserved.");
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task DistantSpeechUsesOnlyAnOpenFloorConnectedRoom()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var mapUid = maps.CreateMap(out var mapId);
            var grid = Server.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
            var definitions = Server.ResolveDependency<ITileDefinitionManager>();
            var tile = new Tile(definitions["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= 22; x++)
            {
                for (var y = 0; y <= 14; y++)
                    tiles.Add((new Vector2i(x, y), tile));
            }
            maps.SetTiles(grid, tiles);
            var speaker = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
            var listener = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, 16.5f, 0.5f));
            var speech = Server.System<SpeechAudibilitySystem>();
            var normalRange = SharedChatSystem.VoiceRange * speech.RangeMultiplier;
            var transforms = Server.System<SharedTransformSystem>();
            try
            {
                Assert.That(speech.CanHear(speaker, listener, normalRange), Is.False);
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.True,
                    "Normal speech should remain audible farther away in the same open room.");
                Assert.That(speech.CanHear(speaker, listener, SharedChatSystem.WhisperMuffledRange), Is.False);
                transforms.SetCoordinates(listener, new EntityCoordinates(grid.Owner, 13.5f, 13.5f));
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.True,
                    "Room range must use diagonal distance, not a four-direction Manhattan detour.");
                transforms.SetCoordinates(listener, new EntityCoordinates(grid.Owner, 22.5f, 0.5f));
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.False);

                transforms.SetCoordinates(listener, new EntityCoordinates(grid.Owner, 16.5f, 0.5f));
                var barrier = new List<EntityUid>();
                for (var y = 0; y <= 14; y++)
                    barrier.Add(SEntMan.SpawnEntity("AcousticTestDoor", new EntityCoordinates(grid.Owner, 8.5f, y + 0.5f)));
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.False,
                    "The extra room range must not carry speech through a closed barrier.");
                foreach (var entity in barrier)
                    Server.System<SharedPhysicsSystem>().SetCanCollide(entity, false);
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.True);

                var emptyTiles = new List<(Vector2i, Tile)>();
                for (var y = 0; y <= 14; y++)
                    emptyTiles.Add((new Vector2i(8, y), Tile.Empty));
                maps.SetTiles(grid, emptyTiles);
                Assert.That(speech.CanHear(speaker, listener, normalRange, allowRoomRange: true), Is.False,
                    "The room extension cannot use space between disconnected floors as a shortcut.");
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task LocalChatDoesNotDeliverUnreadableSpeechThroughInsulatedWall()
    {
        EntityUid mapUid = default;
        EntityUid speaker = default;
        EntityUid listener = default;
        EntityUid door = default;
        var previousEntity = ServerSession.AttachedEntity;
        var messages = new List<ChatMessage>();
        var chatUi = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        Action<ChatMessage> received = message => messages.Add(message);
        await Client.WaitPost(() => chatUi.MessageAdded += received);
        try
        {
            await Server.WaitPost(() =>
            {
                var maps = Server.System<SharedMapSystem>();
                mapUid = maps.CreateMap(out var mapId);
                var grid = Server.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
                var definitions = Server.ResolveDependency<ITileDefinitionManager>();
                var tile = new Tile(definitions["Plating"].TileId);
                var tiles = new List<(Vector2i, Tile)>();
                for (var x = -4; x <= 20; x++)
                {
                    for (var y = -2; y <= 2; y++)
                        tiles.Add((new Vector2i(x, y), tile));
                }
                maps.SetTiles(grid, tiles);
                for (var y = -2; y <= 2; y++)
                {
                    if (y != 0)
                        SEntMan.SpawnEntity("AcousticTestWall", new EntityCoordinates(grid.Owner, 0.5f, y + 0.5f));
                }
                door = SEntMan.SpawnEntity("AcousticTestDoor", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
                SEntMan.GetComponent<SoundOcclusionComponent>(door).OcclusionPerMeter = 64f;
                speaker = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, -1.5f, 0.5f));
                listener = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, 2.5f, 0.5f));
                Server.PlayerMan.SetAttachedEntity(ServerSession, listener);
            });
            await Pair.RunTicksSync(10);
            await SendTestSpeech(speaker, "Акустика закрыто.", InGameICChatType.Speak);
            Assert.That(messages.Exists(message => message.Channel == ChatChannel.Local && message.Message.Contains("Акустика закрыто")), Is.False,
                "Unreadable speech must not be sent to the client, not merely hidden by a chat filter.");
            Assert.That(messages.Exists(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь."), Is.True,
                "A visible but inaudible speaker must still produce a neutral speech notice.");
            Assert.That(messages.Exists(message => message.WrappedMessage.Contains("Акустика закрыто")), Is.False,
                "The notice must not leak words in its wrapped text either.");

            await Server.WaitPost(() =>
            {
                var blind = SEntMan.EnsureComponent<BlindableComponent>(listener);
                Server.System<BlindableSystem>().AdjustEyeDamage((listener, blind), blind.MaxDamage);
            });
            var visibleNotices = messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count;
            await SendTestSpeech(speaker, "Акустика слепота.", InGameICChatType.Speak);
            Assert.That(messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count,
                Is.EqualTo(visibleNotices), "A blind listener must not receive a visual speech notice.");
            await Server.WaitPost(() =>
            {
                var blind = SEntMan.GetComponent<BlindableComponent>(listener);
                Server.System<BlindableSystem>().AdjustEyeDamage((listener, blind), -blind.MaxDamage);
            });

            await Server.WaitPost(() =>
            {
                SEntMan.DeleteEntity(door);
                var coordinates = SEntMan.GetComponent<TransformComponent>(speaker).Coordinates;
                door = SEntMan.SpawnEntity("AcousticTestOpaqueDoor", new EntityCoordinates(coordinates.EntityId, 0.5f, 0.5f));
                SEntMan.GetComponent<SoundOcclusionComponent>(door).OcclusionPerMeter = 64f;
            });
            await Pair.RunTicksSync(10);
            var notices = messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count;
            await SendTestSpeech(speaker, "Акустика за стеной.", InGameICChatType.Speak);
            Assert.That(messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count,
                Is.EqualTo(notices), "Opaque barriers must hide even the visual indication of speech.");

            await SendTestSpeech(speaker, "Акустика жест.", InGameICChatType.Emote);
            Assert.That(messages.Exists(message => message.Channel == ChatChannel.Emotes && message.Message.Contains("Акустика жест")), Is.True,
                "Visual emotes must not be filtered as speech.");

            await Server.WaitPost(() => Server.System<SharedPhysicsSystem>().SetCanCollide(door, false));
            await SendTestSpeech(speaker, "Акустика открыто.", InGameICChatType.Speak);
            Assert.That(messages.Exists(message => message.Channel == ChatChannel.Local && message.Message.Contains("Акустика открыто")), Is.True);

            await Server.WaitPost(() =>
            {
                var coordinates = SEntMan.GetComponent<TransformComponent>(speaker).Coordinates;
                Server.System<OccluderSystem>().SetEnabled(door, false);
                Server.System<SharedTransformSystem>().SetCoordinates(listener, new EntityCoordinates(coordinates.EntityId, 14f, 0.5f));
            });
            await Pair.RunTicksSync(10);
            await SendTestSpeech(speaker, "Акустика дальняя комната.", InGameICChatType.Speak);
            Assert.That(messages.Exists(message => message.Channel == ChatChannel.Local && message.Message.Contains("Акустика дальняя комната")), Is.True,
                "Readable normal speech must reach the far side of the same open room.");
            notices = messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count;
            await SendTestSpeech(speaker, "Акустика секретный шёпот.", InGameICChatType.Whisper);
            Assert.That(messages.Exists(message => message.Message.Contains("Акустика секретный") || message.WrappedMessage.Contains("Акустика секретный")), Is.False);
            Assert.That(messages.FindAll(message => message.Channel == ChatChannel.Whisper && message.Message == "Неразборчивая речь.").Count,
                Is.GreaterThan(notices), "A distant visible whisper should show an attempt to speak, not silence.");
        }
        finally
        {
            await Client.WaitPost(() => chatUi.MessageAdded -= received);
            await Server.WaitPost(() =>
            {
                Server.PlayerMan.SetAttachedEntity(ServerSession, previousEntity);
                SEntMan.DeleteEntity(mapUid);
            });
        }
    }

    private async Task SendTestSpeech(EntityUid speaker, string text, InGameICChatType type)
    {
        await Server.WaitPost(() => Server.System<Content.Server.Chat.Systems.ChatSystem>().TrySendInGameICMessage(
            speaker, text, type, ChatTransmitRange.Normal, hideLog: true, nameOverride: "Acoustic source",
            checkRadioPrefix: false, ignoreActionBlocker: true, bypassEnglishFilter: true));
        await Pair.RunTicksSync(10);
    }

    private EntityUid SpawnOnGrid(string prototype, EntityUid grid, int x, int y)
    {
        return CEntMan.SpawnEntity(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
    }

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
            var closedOcclusion = physics.GetWorldAABB(door).Width * material.OcclusionPerMeter *
                Client.ResolveDependency<IConfigurationManager>().GetCVar(CCVars220.AcousticOcclusionStrength);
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
