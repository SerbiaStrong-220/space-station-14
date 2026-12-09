// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.Numerics;
using Content.Client.SS220.Audio;
using Content.Server.Administration.Managers;
using Robust.Client.Console;
using Robust.Client.Graphics;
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
using Robust.Shared.Map.Components;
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

    [Test]
    public async Task AcousticCvarsAreAvailableFromClientConsoleAndDebugCommandMatchesBuild()
    {
        var previousStrength = 0f;
        await Server.WaitAssertion(() =>
        {
            previousStrength = Server.CfgMan.GetCVar(CCVars220.AcousticOcclusionStrength);
            var controls = Server.ResolveDependency<CVarControlManager>();
            var allowed = controls.GetAllRunnableCvars(ServerSession);
            foreach (var definition in new[]
                     {
                         CCVars220.AcousticOcclusionStrength, CCVars220.AcousticSpeechOcclusionStrength,
                         CCVars220.AcousticRangeMultiplier, CCVars220.AcousticRoomSpeechRange,
                     })
            {
                var control = controls.GetCVar(definition.Name);
                Assert.That(control, Is.Not.Null);
                Assert.That(allowed.Exists(cvar => cvar.Name == definition.Name), Is.True,
                    "The attached administrator must be permitted to use changecvar for this parameter.");
                Assert.That(control.ShortHelp, Is.Not.Null.And.Not.Empty);
                Assert.That(control.LongHelp, Is.Not.Null.And.Not.Empty);
            }
        });

        try
        {
            await Client.WaitPost(() => Client.ResolveDependency<IClientConsoleHost>()
                .ExecuteCommand("changecvar audio.acoustic_occlusion_strength 0.25"));
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() => Assert.That(Server.CfgMan.GetCVar(CCVars220.AcousticOcclusionStrength), Is.EqualTo(0.25f),
                "A command entered in the client console must change the authoritative server value."));
            await Client.WaitAssertion(() =>
            {
                Assert.That(Client.ResolveDependency<IConfigurationManager>().GetCVar(CCVars220.AcousticOcclusionStrength), Is.EqualTo(0.25f));
                var console = Client.ResolveDependency<IClientConsoleHost>();
#if DEBUG
                Assert.That(console.AvailableCommands.ContainsKey("acoustic_debug"), Is.True);
                var overlays = Client.ResolveDependency<IOverlayManager>();
                console.ExecuteCommand("acoustic_debug on");
                Assert.That(overlays.HasOverlay<AcousticDebugOverlay>(), Is.True);
                console.ExecuteCommand("acoustic_debug on");
                console.ExecuteCommand("acoustic_debug off");
                Assert.That(overlays.HasOverlay<AcousticDebugOverlay>(), Is.False);
#else
                Assert.That(console.AvailableCommands.ContainsKey("acoustic_debug"), Is.False);
#endif
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars220.AcousticOcclusionStrength, previousStrength));
            await Pair.RunTicksSync(10);
        }
    }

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
                    Assert.That(closed, Is.GreaterThan(0f), "A closed airlock must retain material occlusion with the strict default.");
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

    private static readonly ProtoId<EntityPrototype>[] SpeechTransmittingDoors =
    [
        "Airlock", "AirlockGlass", "AirlockExternal", "AirlockExternalGlass", "AirlockShuttle", "AirlockGlassShuttle",
        "Windoor", "WindoorSecure", "WindoorPlasma", "WindoorSecurePlasma", "WindoorUranium", "WindoorSecureUranium",
        "CultYoggAirlock",
    ];

    [Test]
    public async Task ClosedProductionDoorsTransmitAudioThreeTilesBeyondTheDoor()
    {
        await Client.WaitAssertion(() =>
        {
            var grid = CreateAcousticRoom(out var mapId);
            var maps = Client.System<SharedMapSystem>();
            var transforms = Client.System<SharedTransformSystem>();
            var physics = Client.System<SharedPhysicsSystem>();
            var audio = Client.System<ClientAudioSystem>();
            var system = Client.System<SoundOcclusionSystem>();
            var listenerUid = SpawnOnGrid(null, grid.Owner, -1, 0);
            var listenerPosition = new MapCoordinates(-0.5f, 0.5f, mapId);
            var emitter = SpawnOnGrid(null, grid.Owner, 3, 0);
            var stream = audio.PlayEntity(new SoundPathSpecifier("/Audio/Effects/beep1.ogg"), Filter.Local(), emitter, false,
                AudioParams.Default.WithLoop(true).WithMaxDistance(15f));
            Assert.That(stream, Is.Not.Null);
            try
            {
                foreach (var prototype in SpeechTransmittingDoors)
                {
                    var door = SpawnOnGrid(prototype, grid.Owner, 0, 0);
                    // Windoors occupy a tile edge. Rotate the barrier so it separates this room's left and right halves.
                    transforms.SetLocalRotation(door, Angle.FromDegrees(90));
                    try
                    {
                        Assert.That(CEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(door).CanCollide,
                            Is.True, $"{prototype} must be tested closed.");
                        for (var depth = 1; depth <= 3; depth++)
                        {
                            transforms.SetLocalPosition(emitter, new Vector2(depth + 0.5f, 0.5f));
                            var distance = depth + 1f;
                            var delta = new Vector2(distance, 0f);
                            var direct = audio.GetOcclusion(listenerPosition, delta, distance, emitter);
                            Assert.That(direct, Is.GreaterThan(0f).And.LessThanOrEqualTo(3.1f),
                                $"{prototype}: speech {depth} tiles beyond the door must remain muffled, not effectively silent.");
                            // These are the engine's filter formulas, not a claim about measured speech intelligibility.
                            Assert.That(MathF.Exp(-direct), Is.GreaterThan(0.04f),
                                $"{prototype}: retain some high-frequency transmission needed for speech.");
                            Assert.That(MathF.Exp(-direct * 0.3f), Is.GreaterThan(0.39f),
                                $"{prototype}: clients without EFX must also retain audible transmission.");
                            system.UpdateAcoustics(listenerUid, listenerPosition);
                            SettleAcoustics(listenerUid, listenerPosition);
                            var cached = audio.GetOcclusion(listenerPosition, delta, distance, emitter);
                            Assert.That(cached, Is.GreaterThan(0f).And.LessThanOrEqualTo(direct + 0.001f));
                        }

                        physics.SetCanCollide(door, false);
                        Assert.That(audio.GetOcclusion(listenerPosition, new Vector2(4f, 0f), 4f, emitter),
                            Is.EqualTo(0f).Within(0.001f), $"{prototype}: an open door must not attenuate speech.");
                    }
                    finally
                    {
                        CEntMan.DeleteEntity(door);
                    }
                }

                foreach (var prototype in new ProtoId<EntityPrototype>[] { "HighSecDoor", "BlastDoor" })
                {
                    var barrier = SpawnOnGrid(prototype, grid.Owner, 0, 0);
                    try
                    {
                        Assert.That(audio.GetOcclusion(listenerPosition, new Vector2(4f, 0f), 4f, emitter), Is.GreaterThan(32f),
                            $"{prototype}: heavy barriers must retain their strong sound insulation.");
                    }
                    finally
                    {
                        CEntMan.DeleteEntity(barrier);
                    }
                }
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task ClosedProductionDoorsDeliverSpeechThreeTilesBeyondTheDoor()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            var grid = Server.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
            var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -6; x <= 6; x++)
            {
                for (var y = -6; y <= 6; y++)
                    tiles.Add((new Vector2i(x, y), tile));
            }
            maps.SetTiles(grid, tiles);
            for (var y = -6; y <= 6; y++)
            {
                if (y != 0)
                    SEntMan.SpawnEntity("AcousticTestWall", new EntityCoordinates(grid.Owner, 0.5f, y + 0.5f));
            }

            var transforms = Server.System<SharedTransformSystem>();
            var speech = Server.System<SpeechAudibilitySystem>();
            var listener = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, -0.5f, 0.5f));
            var speaker = SEntMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, 3.5f, 0.5f));
            var range = SharedChatSystem.VoiceRange * speech.RangeMultiplier;
            try
            {
                foreach (var prototype in SpeechTransmittingDoors)
                {
                    var door = SEntMan.SpawnEntity(prototype, new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
                    transforms.SetLocalRotation(door, Angle.FromDegrees(90));
                    try
                    {
                        Assert.That(SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(door).CanCollide,
                            Is.True, $"{prototype} must be tested closed.");
                        for (var depth = 1; depth <= 3; depth++)
                        {
                            transforms.SetLocalPosition(speaker, new Vector2(depth + 0.5f, 0.5f));
                            Assert.That(speech.CanHear(speaker, listener, range), Is.True,
                                $"{prototype}: normal speech {depth} tiles beyond the door must reach the listener.");
                            Assert.That(speech.CanHear(listener, speaker, range), Is.True,
                                $"{prototype}: speech transmission must work in both directions.");
                        }
                        Assert.That(speech.CanHear(speaker, listener, 3f), Is.False,
                            "Door permeability must not bypass the original distance limit.");
                    }
                    finally
                    {
                        SEntMan.DeleteEntity(door);
                    }
                }
            }
            finally
            {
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
                var config = Server.ResolveDependency<IConfigurationManager>();
                var audioStrength = config.GetCVar(CCVars220.AcousticOcclusionStrength);
                var speechStrength = config.GetCVar(CCVars220.AcousticSpeechOcclusionStrength);
                try
                {
                    config.SetCVar(CCVars220.AcousticOcclusionStrength, 0f);
                    Assert.That(speech.CanHear(speaker, listener, range), Is.False,
                        "Audio tuning must not change which words the server sends to the listener.");
                    config.SetCVar(CCVars220.AcousticSpeechOcclusionStrength, 0f);
                    Assert.That(speech.CanHear(speaker, listener, range), Is.True);
                }
                finally
                {
                    config.SetCVar(CCVars220.AcousticOcclusionStrength, audioStrength);
                    config.SetCVar(CCVars220.AcousticSpeechOcclusionStrength, speechStrength);
                }

                foreach (var target in new[] { door, speaker, listener, grid.Owner, mapUid })
                {
                    SEntMan.EnsureComponent<IgnoreSoundOcclusionComponent>(target);
                    Assert.That(speech.CanHear(speaker, listener, range), Is.True,
                        "An obstacle, emitter, listener, grid or map exemption must remove material loss.");
                    Assert.That(speech.CanHear(speaker, listener, 4f), Is.False,
                        "Exemptions must not extend speech range.");
                    SEntMan.RemoveComponent<IgnoreSoundOcclusionComponent>(target);
                    Assert.That(speech.CanHear(speaker, listener, range), Is.False);
                }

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
    public async Task DoorOcclusionAndReverbFollowOpenClosedOpenTransitions()
    {
        await Client.WaitAssertion(() =>
        {
            var maps = Client.System<SharedMapSystem>();
            var grid = CreateAcousticRoom(out var mapId);
            try
            {
                var door = SpawnOnGrid("AcousticTestDoor", grid.Owner, 0, 0);
                var physics = Client.System<SharedPhysicsSystem>();
                physics.SetCanCollide(door, false);
                var listenerUid = SpawnOnGrid(null, grid.Owner, -2, 0);
                var remoteEmitter = SpawnOnGrid(null, grid.Owner, 2, 0);
                var nearbyEmitter = SpawnOnGrid(null, grid.Owner, -4, 0);
                var listenerPosition = new MapCoordinates(-1.5f, 0.5f, mapId);
                var system = Client.System<SoundOcclusionSystem>();
                var audio = Client.System<ClientAudioSystem>();
                var sound = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");
                var parameters = AudioParams.Default.WithLoop(true).WithMaxDistance(15f);
                var remote = audio.PlayEntity(sound, Filter.Local(), remoteEmitter, false, parameters);
                var nearby = audio.PlayEntity(sound, Filter.Local(), nearbyEmitter, false, parameters);
                Assert.That(remote, Is.Not.Null);
                Assert.That(nearby, Is.Not.Null);

                var listener = SettleAcoustics(listenerUid, listenerPosition);
                var delta = new Vector2(4f, 0f);
                Assert.That(listener.Environment, Is.EqualTo(AcousticEnvironment.Room));
                Assert.That(listener.Auxiliary, Is.Not.Null);
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, remoteEmitter), Is.EqualTo(0f).Within(0.001f));
                Assert.That(remote.Value.Component.Auxiliary, Is.EqualTo(listener.Auxiliary));
                Assert.That(nearby.Value.Component.Auxiliary, Is.EqualTo(listener.Auxiliary));

                physics.SetCanCollide(door, true);
                var closedOcclusion = GetDoorOcclusion(door);
                Assert.That(closedOcclusion, Is.GreaterThan(0f));
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, remoteEmitter), Is.EqualTo(closedOcclusion).Within(0.001f),
                    "Closing the door must reject the cached open path before the field is rebuilt.");
                system.UpdateAcoustics(listenerUid, listenerPosition);
                Assert.That(remote.Value.Component.Auxiliary, Is.Null,
                    "The next audio update must not let an unfiltered reverb send bypass the closed door.");
                Assert.That(nearby.Value.Component.Auxiliary, Is.EqualTo(listener.Auxiliary),
                    "Closing a remote door must not remove reverb from a source beside the listener.");
                SettleAcoustics(listenerUid, listenerPosition);
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, remoteEmitter), Is.EqualTo(closedOcclusion).Within(0.001f));
                Assert.That(remote.Value.Component.Auxiliary, Is.Null);

                physics.SetCanCollide(door, false);
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, remoteEmitter), Is.EqualTo(0f).Within(0.001f),
                    "Reopening must reject the cached closed path immediately.");
                SettleAcoustics(listenerUid, listenerPosition);
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, remoteEmitter), Is.EqualTo(0f).Within(0.001f));
                Assert.That(remote.Value.Component.Auxiliary, Is.EqualTo(listener.Auxiliary),
                    "Reverb must return after the passage is reopened.");
                Assert.That(nearby.Value.Component.Auxiliary, Is.EqualTo(listener.Auxiliary));
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task OcclusionExemptionsInvalidateCachedBarrierImmediately()
    {
        await Client.WaitAssertion(() =>
        {
            var maps = Client.System<SharedMapSystem>();
            var grid = CreateAcousticRoom(out var mapId);
            try
            {
                var door = SpawnOnGrid("AcousticTestDoor", grid.Owner, 0, 0);
                var listenerUid = SpawnOnGrid(null, grid.Owner, -2, 0);
                var emitter = SpawnOnGrid(null, grid.Owner, 2, 0);
                var listenerPosition = new MapCoordinates(-1.5f, 0.5f, mapId);
                var system = Client.System<SoundOcclusionSystem>();
                var audio = Client.System<ClientAudioSystem>();
                var stream = audio.PlayEntity(new SoundPathSpecifier("/Audio/Effects/beep1.ogg"), Filter.Local(), emitter, false,
                    AudioParams.Default.WithLoop(true).WithMaxDistance(15f));
                Assert.That(stream, Is.Not.Null);
                SettleAcoustics(listenerUid, listenerPosition);
                var delta = new Vector2(4f, 0f);
                var closedOcclusion = GetDoorOcclusion(door);
                Assert.That(closedOcclusion, Is.GreaterThan(0f));
                Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, emitter), Is.EqualTo(closedOcclusion).Within(0.001f));
                var mapUid = CEntMan.GetComponent<TransformComponent>(grid.Owner).MapUid!.Value;

                foreach (var target in new[] { door, emitter, listenerUid, grid.Owner, mapUid })
                {
                    CEntMan.EnsureComponent<IgnoreSoundOcclusionComponent>(target);
                    Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, emitter), Is.EqualTo(0f),
                        "Adding an exemption must not reuse cached material loss.");
                    system.UpdateAcoustics(listenerUid, listenerPosition);
                    CEntMan.RemoveComponent<IgnoreSoundOcclusionComponent>(target);
                    Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, emitter), Is.EqualTo(closedOcclusion).Within(0.001f),
                        "Removing an exemption must restore occlusion before rebuilding the field.");
                    SettleAcoustics(listenerUid, listenerPosition);
                    Assert.That(audio.GetOcclusion(listenerPosition, delta, 4f, emitter), Is.EqualTo(closedOcclusion).Within(0.001f));
                }
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [Test]
    public async Task MovingGridsInvalidateGeometryExactlyOnce()
    {
        await Client.WaitAssertion(() =>
        {
            var maps = Client.System<SharedMapSystem>();
            var grid = CreateAcousticRoom(out var mapId);
            try
            {
                var listenerUid = SpawnOnGrid(null, grid.Owner, -2, 0);
                SettleAcoustics(listenerUid, new MapCoordinates(-1.5f, 0.5f, mapId));
                var geometry = CEntMan.GetComponent<AcousticGridComponent>(grid.Owner);
                var transforms = Client.System<SharedTransformSystem>();
                var foreign = Client.ResolveDependency<IMapManager>().CreateGridEntity(mapId);
                maps.SetTiles(foreign, [(Vector2i.Zero, maps.GetTileRef(grid, Vector2i.Zero).Tile)]);
                transforms.SetLocalPosition(foreign.Owner, new Vector2(40f, 0f));
                var revision = geometry.Revision;

                transforms.SetLocalPosition(foreign.Owner, new Vector2(20f, 0f));
                Assert.That(geometry.Revision, Is.GreaterThan(revision),
                    "An uncached moving grid must invalidate nearby geometry.");

                revision = geometry.Revision;
                transforms.SetLocalPosition(grid.Owner, Vector2.UnitY);
                Assert.That(geometry.Revision, Is.EqualTo(revision + 1),
                    "A cached grid must be handled once, not by both move handlers.");
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    private Entity<MapGridComponent> CreateAcousticRoom(out MapId mapId)
    {
        var maps = Client.System<SharedMapSystem>();
        maps.CreateMap(out mapId);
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
                if (x == -6 || x == 6 || y == -6 || y == 6 || x == 0 && y != 0)
                    SpawnOnGrid("AcousticTestWall", grid.Owner, x, y);
            }
        }
        return grid;
    }

    private AcousticListenerComponent SettleAcoustics(EntityUid listenerUid, MapCoordinates position)
    {
        var system = Client.System<SoundOcclusionSystem>();
        // Wait for actual solver completion, not an arbitrary number of simulated frames.
        for (var update = 0; update < AcousticListenerComponent.CellCount; update++)
        {
            system.UpdateAcoustics(listenerUid, position);
            var listener = CEntMan.GetComponent<AcousticListenerComponent>(listenerUid);
            if (listener.FieldReady && listener.LinkReady && listener.Frontier.Count == 0 && listener.PendingNode < 0)
                return listener;
        }
        throw new AssertionException("Acoustic propagation did not finish within the bounded update count.");
    }

    private float GetDoorOcclusion(EntityUid door)
    {
        var physics = Client.System<SharedPhysicsSystem>();
        var material = CEntMan.GetComponent<SoundOcclusionComponent>(door);
        // Include the collision skin rather than assuming the fixture is exactly one tile wide.
        return physics.GetWorldAABB(door).Width * material.OcclusionPerMeter *
            Client.ResolveDependency<IConfigurationManager>().GetCVar(CCVars220.AcousticOcclusionStrength);
    }
}
