// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using System.Numerics;
using System.Linq;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.SS220.Shuttles.UI;
using Content.Shared.Station.Components;
using Robust.Shared.Spawners;
using ServerNav = Content.Server.SS220.Shuttles.UI.ShuttleNavInfoSystem;
using ClientNav = Content.Client.SS220.Shuttles.UI.ShuttleNavInfoSystem;
using Content.IntegrationTests.Fixtures;
using Content.Server.SS220.Forcefield.Systems;
using Content.Server.SS220.Pvs;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.SS220.Forcefield.Components;
using Content.Shared.SS220.Forcefield.Shapes;
using Robust.Shared;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.SS220.Pvs;

[TestFixture]
public sealed class NavigationPvsOverrideTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Destructive = true };

    [Test]
    public async Task RadarAndProximityOverridesAreIndependent()
    {
        var map = await Pair.CreateTestMap();
        var session = ServerSession!;
        var maps = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var fields = Server.System<ForcefieldSystem>();
        var pvs = Server.System<NavigationPvsOverrideSystem>();
        var ui = Server.System<SharedUserInterfaceSystem>();
        var serverNav = Server.System<ServerNav>();
        var clientNav = Client.System<ClientNav>();
        var shuttles = Server.System<ShuttleConsoleSystem>();
        var station = Server.System<StationSystem>();
        EntityUid actor = default;
        EntityUid radarOne = default;
        EntityUid radarTwo = default;
        EntityUid field = default;
        EntityUid otherMap = default;
        MapId otherMapId = default;
        EntityUid stationEntity = default;
        EntityUid cargoConsole = default;
        EntityUid remoteGrid = default;
        EntityUid localProjectile = default;
        EntityUid remoteProjectile = default;
        EntityUid hiddenProjectile = default;
        NetEntity netLocalProjectile = default;
        NetEntity netRemoteProjectile = default;
        NetEntity netHiddenProjectile = default;
        NetEntity netField = default;
        Vector2 fieldWorld = default;
        SessionPvsEntry entry = default;

        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CVars.NetPVS, true);
            var grid = map.GridCoords.EntityId;
            var gridComp = SEntMan.GetComponent<MapGridComponent>(grid);
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    maps.SetTile(grid, gridComp, new Vector2i(x, y), new Tile(map.Tile.Tile.TypeId));
            }

            actor = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, actor), Is.True);
            if (session.Status != SessionStatus.InGame)
                Server.PlayerMan.JoinGame(session);

            radarOne = SEntMan.SpawnEntity("ComputerRadar", new EntityCoordinates(grid, 1.5f, 0.5f));
            radarTwo = SEntMan.SpawnEntity("ComputerRadar", new EntityCoordinates(grid, 0.5f, 1.5f));
            otherMap = maps.CreateMap(out otherMapId);
            // Far outside normal entity PVS. The field can later extend to the actor without moving its origin.
            fieldWorld = transform.GetMapCoordinates(actor).Position + new Vector2(90f, 0f);
            field = SEntMan.SpawnEntity("forcefield220", new EntityCoordinates(map.MapUid, fieldWorld));
            netField = SEntMan.GetNetEntity(field);
            entry = new SessionPvsEntry(field, session);
            var comp = SEntMan.GetComponent<ForcefieldComponent>(field);
            comp.Params.Shape = new ForcefieldCircle(6f, 0.5f, Vector2.Zero, 16);
            fields.RefreshFigure((field, comp));
        });

        await Pair.RunTicksSync(8);
        await AssertSources(false, false);
        await AssertClientVisible(false);

        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.TryOpenUi(radarOne, RadarConsoleUiKey.Key, actor), Is.True);
            Assert.That(ui.TryOpenUi(radarTwo, RadarConsoleUiKey.Key, actor), Is.True);
        });
        await Pair.RunTicksSync(5);
        await AssertSources(true, false);
        await AssertClientVisible(true);
        // Two radar windows for one session must receive a shot on their map only once.
        await AssertHitscanMaps(map.MapId);

        // The same entity is now required by both the open radar and nearby field geometry.
        await Server.WaitPost(() => SetRadius(90f));
        await Pair.RunTicksSync(5);
        await AssertSources(true, true);
        await Server.WaitPost(() => ui.CloseUi(radarOne, RadarConsoleUiKey.Key, actor));
        await Pair.RunTicksSync(5);
        await AssertSources(true, true);
        await Server.WaitPost(() => ui.CloseUi(radarTwo, RadarConsoleUiKey.Key, actor));
        await Pair.RunTicksSync(5);
        await AssertSources(false, true);
        await AssertClientVisible(true);
        await Server.WaitPost(() => SetRadius(6f));
        await Pair.RunTicksSync(5);
        await AssertSources(false, false);
        await AssertClientVisible(false);

        // Release the two sources in the reverse order too.
        await Server.WaitAssertion(() => Assert.That(ui.TryOpenUi(radarOne, RadarConsoleUiKey.Key, actor), Is.True));
        await Server.WaitPost(() => SetRadius(90f));
        await Pair.RunTicksSync(5);
        await AssertSources(true, true);
        await Server.WaitPost(() => SetRadius(6f));
        await Pair.RunTicksSync(5);
        await AssertSources(true, false);
        await AssertClientVisible(true);

        // A console's navigation state cannot display entities on another map.
        await Server.WaitPost(() => transform.SetCoordinates(field, new EntityCoordinates(otherMap, fieldWorld)));
        await Pair.RunTicksSync(5);
        await AssertSources(false, false);
        await AssertClientVisible(false);
        await Server.WaitPost(() => transform.SetCoordinates(field, new EntityCoordinates(map.MapUid, fieldWorld)));
        await Pair.RunTicksSync(5);
        await AssertSources(true, false);
        await AssertClientVisible(true);

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, null));
        await Pair.RunTicksSync(5);
        await AssertSources(false, false);
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, actor));
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            if (!ui.IsUiOpen(radarOne, RadarConsoleUiKey.Key, actor))
                Assert.That(ui.TryOpenUi(radarOne, RadarConsoleUiKey.Key, actor), Is.True);
        });
        await Pair.RunTicksSync(5);
        await AssertSources(true, false);

        // Exercise the real drone-console resolver, not an artificial UI state. The cargo console
        // is on the actor's station, while the actual cargo shuttle is on a different map.
        await Server.WaitAssertion(() =>
        {
            var grid = map.GridCoords.EntityId;
            // The station must be a separate nullspace entity, as in production. Marking the
            // map entity itself as a station would recursively globally override every child.
            stationEntity = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationDataComponent>(stationEntity);
            station.AddGridToStation(stationEntity, grid);
            var remote = Server.ResolveDependency<IMapManager>().CreateGridEntity(otherMap);
            remoteGrid = remote.Owner;
            maps.SetTile(remoteGrid, remote.Comp, Vector2i.Zero, new Tile(map.Tile.Tile.TypeId));
            SEntMan.EnsureComponent<CargoShuttleComponent>(remoteGrid);
            station.AddGridToStation(stationEntity, remoteGrid);
            SEntMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(remoteGrid, 0.5f, 0.5f));
            cargoConsole = SEntMan.SpawnEntity("ComputerShuttleCargo", new EntityCoordinates(grid, -0.5f, 0.5f));
            shuttles.RefreshShuttleConsoles(grid);
            Assert.That(ui.TryOpenUi(cargoConsole, ShuttleConsoleUiKey.Key, actor), Is.True);
            Assert.That(ui.TryGetUiState<ShuttleBoundUserInterfaceState>(cargoConsole, ShuttleConsoleUiKey.Key, out var state), Is.True);
            Assert.That(state!.NavState.Coordinates, Is.Not.Null);
            Assert.That(SEntMan.GetEntity(state.NavState.Coordinates!.Value.NetEntity), Is.EqualTo(remoteGrid));

            // Use existing gameplay projectile prototypes. Suppress only their normal despawn timers
            // so this test isolates navigation visibility rather than projectile lifetime.
            localProjectile = SpawnProjectile("BulletGrenadeBaton", map.MapUid, fieldWorld + new Vector2(0f, 6f));
            remoteProjectile = SpawnProjectile("BulletGrenadeBaton", otherMap, fieldWorld + new Vector2(0f, 8f));
            hiddenProjectile = SpawnProjectile("BulletCap", otherMap, fieldWorld + new Vector2(0f, 200f));
            netLocalProjectile = SEntMan.GetNetEntity(localProjectile);
            netRemoteProjectile = SEntMan.GetNetEntity(remoteProjectile);
            netHiddenProjectile = SEntMan.GetNetEntity(hiddenProjectile);
        });
        await Pair.RunTicksSync(5);
        await AssertProjectileSources(local: true, remote: true);
        await AssertEntityVisible(netLocalProjectile, true);
        await AssertEntityVisible(netRemoteProjectile, true);
        await AssertEntityVisible(netHiddenProjectile, false);
        await AssertHitscanMaps(map.MapId, otherMapId);

        // Closing the station radar must leave the cargo view operating on its remote map.
        await Server.WaitPost(() => ui.CloseUi(radarOne, RadarConsoleUiKey.Key, actor));
        await Pair.RunTicksSync(5);
        await AssertProjectileSources(local: false, remote: true);
        await AssertEntityVisible(netLocalProjectile, false);
        await AssertEntityVisible(netRemoteProjectile, true);
        await AssertHitscanMaps(otherMapId);

        // FTL relocates the displayed grid between maps. The UI actor and console stay on the station.
        await Server.WaitPost(() => transform.SetCoordinates(remoteGrid, new EntityCoordinates(map.MapUid, 250f, 0f)));
        await Pair.RunTicksSync(5);
        await AssertProjectileSources(local: true, remote: false);
        await AssertEntityVisible(netLocalProjectile, true);
        await AssertEntityVisible(netRemoteProjectile, false);
        await AssertHitscanMaps(map.MapId);
        await AssertSources(true, false);

        // Closing the final navigation BUI releases its same-map projectile and field overrides.
        await Server.WaitPost(() => ui.CloseUi(cargoConsole, ShuttleConsoleUiKey.Key, actor));
        await Pair.RunTicksSync(5);
        await AssertProjectileSources(local: false, remote: false);
        await AssertEntityVisible(netLocalProjectile, false);
        await AssertEntityVisible(netRemoteProjectile, false);
        await AssertSources(false, false);
        await AssertClientVisible(false);
        await AssertHitscanMaps();
        await Server.WaitPost(() => SEntMan.DeleteEntity(field));
        await Pair.RunTicksSync(5);
        await AssertSources(false, false);
        await Server.WaitPost(() =>
        {
            Server.PlayerMan.SetAttachedEntity(session, null);
            SEntMan.DeleteEntity(stationEntity);
            SEntMan.DeleteEntity(otherMap);
            SEntMan.DeleteEntity(map.MapUid);
        });
        await Pair.RunTicksSync(3);

        void SetRadius(float radius)
        {
            var comp = SEntMan.GetComponent<ForcefieldComponent>(field);
            ((ForcefieldCircle) comp.Params.Shape).Radius = radius;
            fields.RefreshFigure((field, comp));
        }

        Task AssertSources(bool radar, bool proximity) => Server.WaitAssertion(() =>
        {
            Assert.That(pvs.HasRadarOverride(entry), Is.EqualTo(radar));
            Assert.That(pvs.HasForcefieldOverride(entry), Is.EqualTo(proximity));
        });

        EntityUid SpawnProjectile(string prototype, EntityUid parent, Vector2 position)
        {
            var projectile = SEntMan.SpawnEntity(prototype, new EntityCoordinates(parent, position));
            SEntMan.RemoveComponent<TimedDespawnComponent>(projectile);
            return projectile;
        }

        Task AssertProjectileSources(bool local, bool remote) => Server.WaitAssertion(() =>
        {
            Assert.That(pvs.HasRadarOverride(new SessionPvsEntry(localProjectile, session)), Is.EqualTo(local));
            Assert.That(pvs.HasRadarOverride(new SessionPvsEntry(remoteProjectile, session)), Is.EqualTo(remote));
            Assert.That(pvs.HasRadarOverride(new SessionPvsEntry(hiddenProjectile, session)), Is.False);
        });

        async Task AssertHitscanMaps(params MapId[] expectedMaps)
        {
            await Client.WaitPost(() => clientNav.ClearDrawInfo<ClientNav.HitscanDrawInfo>());
            await Server.WaitPost(() =>
            {
                var info = new ShuttleNavHitscanInfo { Enabled = true, AnimationLength = TimeSpan.FromSeconds(60) };
                serverNav.AddHitscan(new MapCoordinates(Vector2.Zero, map.MapId), new MapCoordinates(Vector2.One, map.MapId), info);
                serverNav.AddHitscan(new MapCoordinates(Vector2.Zero, otherMapId), new MapCoordinates(Vector2.One, otherMapId), info);
            });
            await Pair.RunTicksSync(3);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(
                clientNav.GetDrawInfo<ClientNav.HitscanDrawInfo>().Select(hit => hit.FromCoordinates.MapId).ToArray(),
                Is.EquivalentTo(expectedMaps)));
        }

        Task AssertClientVisible(bool expected) => AssertEntityVisible(netField, expected);

        async Task AssertEntityVisible(NetEntity netEntity, bool expected)
        {
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                // Detached entities can remain in the client entity manager temporarily.
                var visible = CEntMan.TryGetEntity(netEntity, out var entity) &&
                              CEntMan.TryGetComponent<MetaDataComponent>(entity, out var metadata) &&
                              (metadata.Flags & MetaDataFlags.Detached) == 0;
                Assert.That(visible, Is.EqualTo(expected), $"Client PVS visibility for {netEntity}; field={netField}, local={netLocalProjectile}, remote={netRemoteProjectile}, disabled={netHiddenProjectile}.");
            });
        }
    }
}
