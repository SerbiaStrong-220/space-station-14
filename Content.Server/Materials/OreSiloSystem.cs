using System.Numerics;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Pinpointer;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DeviceNetwork.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Robust.Server.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server.Materials;

/// <inheritdoc/>
public sealed class OreSiloSystem : SharedOreSiloSystem
{
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly NavMapSystem _navMap = default!;
    [Dependency] private readonly PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _userInterface = default!;
    [Dependency] private readonly DeviceListSystem _deviceList = default!; // SS220 Add silo linking in mapping
    [Dependency] private readonly MaterialStorageSystem _materialStorage = default!; // ss220 ore silo tweak
    [Dependency] private SharedTransformSystem _xform = default!; //SS220-FIX-Silos

    private const float OreSiloPreloadRangeSquared = 225f; // ~1 screen

    private readonly HashSet<Entity<OreSiloClientComponent>> _clientLookup = new();
    private readonly HashSet<(NetEntity, string, string)> _clientInformation = new();
    //SS220-ore-silo-pvs-optimization begin
    private readonly Dictionary<(EntityUid?, MapId), List<(EntityUid Silo, Vector2 Position)>> _clientsByGrid = new();
    private readonly Stack<List<(EntityUid Silo, Vector2 Position)>> _clientListPool = new();
    private readonly Dictionary<ICommonSession, HashSet<EntityUid>> _sessionSilos = new();
    private readonly HashSet<EntityUid> _desiredSilos = new();
    private readonly HashSet<ICommonSession> _activeSessions = new();
    private readonly HashSet<(EntityUid?, MapId)> _actorGrids = new();
    private readonly List<(ICommonSession Session, TransformComponent Transform)> _actors = new();
    private readonly List<ICommonSession> _inactiveSessions = new();
    //SS220-ore-silo-pvs-optimization end

    // SS220 Add silo linking in mapping begin
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OreSiloComponent, DeviceListUpdateEvent>(OnDeviceListUpdated);
        SubscribeLocalEvent<OreSiloComponent, EntityTerminatingEvent>(OnTerminating); // ss220 ore silo tweak
    }

    private void OnDeviceListUpdated(Entity<OreSiloComponent> entity, ref DeviceListUpdateEvent args)
    {
        SynchronizeWithDeviceList(entity, true);
    }
    // SS220 Add silo linking in mapping end

    // ss220 ore silo tweak start
    private void OnTerminating(Entity<OreSiloComponent> entity, ref EntityTerminatingEvent args)
    {
        if (!TryComp<MaterialStorageComponent>(entity, out var storageComp) || !storageComp.DropOnTerminating)
            return;

        var xform = Transform(entity);
        if (TerminatingOrDeleted(xform.ParentUid))
            return;

        if (xform.GridUid is { } gridUid && TerminatingOrDeleted(gridUid))
            return;

        if (xform.MapUid is { } mapUid && TerminatingOrDeleted(mapUid))
            return;

        foreach (var (material, amount) in storageComp.Storage)
        {
            _materialStorage.SpawnMultipleFromMaterial(amount, material, xform.Coordinates);
        }
    }
    // ss220 ore silo tweak end

    protected override void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {
        if (!_userInterface.IsUiOpen(ent.Owner, OreSiloUiKey.Key))
            return;
        _clientLookup.Clear();
        _clientInformation.Clear();

        var xform = Transform(ent);

        // Sneakily uses override with TComponent parameter
        // SS220 OreSilo works across the entire grid begin
        if (ent.Comp.EntireGrid && xform.GridUid is { } gridUid)
            _entityLookup.GetGridEntities(gridUid, _clientLookup);
        else
            _entityLookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.Range, _clientLookup);
        // SS220 OreSilo works across the entire grid end

        foreach (var client in _clientLookup)
        {
            // don't show already-linked clients.
            if (client.Comp.Silo is not null)
                continue;

            // Don't show clients on the screen if we can't link them.
            if (!CanTransmitMaterials((ent, ent, xform), client))
                continue;

            var netEnt = GetNetEntity(client);
            var name = Identity.Name(client, EntityManager);
            var beacon = _navMap.GetNearestBeaconString(client.Owner, onlyName: true);

            var txt = Loc.GetString("ore-silo-ui-itemlist-entry",
                ("name", name),
                ("beacon", beacon),
                ("linked", ent.Comp.Clients.Contains(client)),
                ("inRange", true));

            _clientInformation.Add((netEnt, txt, beacon));
        }

        // Get all clients of this silo, including those out of range.
        foreach (var client in ent.Comp.Clients)
        {
            var netEnt = GetNetEntity(client);
            var name = Identity.Name(client, EntityManager);
            var beacon = _navMap.GetNearestBeaconString(client, onlyName: true);
            var inRange = CanTransmitMaterials((ent, ent, xform), client);

            var txt = Loc.GetString("ore-silo-ui-itemlist-entry",
                ("name", name),
                ("beacon", beacon),
                ("linked", ent.Comp.Clients.Contains(client)),
                ("inRange", inRange));

            _clientInformation.Add((netEnt, txt, beacon));
        }

        _userInterface.SetUiState(ent.Owner, OreSiloUiKey.Key, new OreSiloBuiState(_clientInformation));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // A linked machine needs to know its silo's state for prediction, even when the silo is far away.
        //SS220-ore-silo-pvs-optimization begin
        // Cache actors and their grids so idle stations do not need any world-position conversions.
        _actors.Clear();
        _activeSessions.Clear();
        _actorGrids.Clear();
        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out _, out var actor, out var actorXform))
        {
            _actors.Add((actor.PlayerSession, actorXform));
            _activeSessions.Add(actor.PlayerSession);
            _actorGrids.Add((actorXform.GridUid, actorXform.MapID));
        }

        if (_actors.Count == 0)
        {
            foreach (var (session, silos) in _sessionSilos)
            {
                foreach (var silo in silos)
                {
                    _pvsOverride.RemoveSessionOverride(silo, session);
                }
            }

            _sessionSilos.Clear();
            return;
        }

        // Cache each linked machine's world position once, including contained machines.
        foreach (var list in _clientsByGrid.Values)
        {
            list.Clear();
            _clientListPool.Push(list);
        }

        _clientsByGrid.Clear();
        var clientQuery = EntityQueryEnumerator<OreSiloClientComponent, TransformComponent>();
        while (clientQuery.MoveNext(out _, out var client, out var xform))
        {
            if (client.Silo is not { } silo || TerminatingOrDeleted(silo))
                continue;

            var key = (xform.GridUid, xform.MapID);
            if (!_actorGrids.Contains(key))
                continue;

            if (!_clientsByGrid.TryGetValue(key, out var list))
            {
                list = _clientListPool.TryPop(out var pooled) ? pooled : new();
                _clientsByGrid.Add(key, list);
            }

            list.Add((silo, _xform.GetWorldPosition(xform)));
        }

        foreach (var (session, actorXform) in _actors)
        {
            _desiredSilos.Clear();

            if (_clientsByGrid.TryGetValue((actorXform.GridUid, actorXform.MapID), out var clients))
            {
                var actorPosition = _xform.GetWorldPosition(actorXform);
                foreach (var (silo, position) in clients)
                {
                    if ((actorPosition - position).LengthSquared() <= OreSiloPreloadRangeSquared)
                        _desiredSilos.Add(silo);
                }
            }

            if (!_sessionSilos.TryGetValue(session, out var current))
            {
                if (_desiredSilos.Count == 0)
                    continue;

                current = new();
                _sessionSilos.Add(session, current);
            }

            // Multiple machines can share a silo: keep it while at least one is in range.
            var changed = false;
            foreach (var silo in current)
            {
                if (_desiredSilos.Contains(silo))
                    continue;

                _pvsOverride.RemoveSessionOverride(silo, session);
                changed = true;
            }

            foreach (var silo in _desiredSilos)
            {
                if (current.Contains(silo))
                    continue;

                _pvsOverride.AddSessionOverride(silo, session);
                changed = true;
            }

            if (changed)
            {
                current.Clear();
                current.UnionWith(_desiredSilos);
            }
        }

        // Actors may lose their entity without disconnecting, or leave the session entirely.
        _inactiveSessions.Clear();
        foreach (var (session, silos) in _sessionSilos)
        {
            if (_activeSessions.Contains(session))
                continue;

            foreach (var silo in silos)
            {
                _pvsOverride.RemoveSessionOverride(silo, session);
            }

            _inactiveSessions.Add(session);
        }

        foreach (var session in _inactiveSessions)
        {
            _sessionSilos.Remove(session);
        }
        //SS220-ore-silo-pvs-optimization end
    }

    // SS220 Add silo linking in mapping begin
    protected override void SynchronizeWithDeviceList(Entity<OreSiloComponent> entity, bool? deviceListPriority = null)
    {
        if (!entity.Comp.SynchronizeWithDeviceList ||
            !TryComp<DeviceListComponent>(entity, out var deviceList))
            return;

        switch (deviceListPriority)
        {
            case null:
                UpdateClientsList(entity, deviceList.Devices, merge: true);
                _deviceList.UpdateDeviceList(entity, entity.Comp.Clients, merge: true);
                break;

            case true:
                UpdateClientsList(entity, deviceList.Devices);
                break;

            case false:
                _deviceList.UpdateDeviceList(entity, entity.Comp.Clients);
                break;
        }
    }
    // SS220 Add silo linking in mapping end
}
