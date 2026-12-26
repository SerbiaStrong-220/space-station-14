// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.SS220.Pvs;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.SS220.Forcefield.Components;
using Content.Shared.SS220.Shuttles.UI;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;
using static Content.Server.Shuttles.Systems.RadarConsoleSystem;
using static Content.Server.Shuttles.Systems.ShuttleConsoleSystem;

namespace Content.Server.SS220.Shuttles.UI;

public sealed partial class ShuttleNavInfoSystem : SharedShuttleNavInfoSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private NavigationPvsOverrideSystem _pvs = default!;

    private readonly HashSet<RadarView> _views = [];
    private readonly List<RadarView> _closedViews = [];
    private readonly Dictionary<MapId, HashSet<ICommonSession>> _receiversByMap = [];
    private readonly List<MapId> _unusedMaps = [];
    private readonly HashSet<ICommonSession> _hitscanReceivers = [];
    private readonly HashSet<SessionPvsEntry> _desiredOverrides = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadarBoundUIOpenedEvent>(args => OnUIOpened(args.OpenedEvent));
        SubscribeLocalEvent<ShuttleConsoleBoundUIOpenedEvent>(args => OnUIOpened(args.OpenedEvent));
        SubscribeLocalEvent<RadarBoundUIClosedEvent>(args => OnUIClosed(args.ClosedEvent));
        SubscribeLocalEvent<ShuttleConsoleBoundUIClosedEvent>(args => OnUIClosed(args.ClosedEvent));
    }

    public override void Shutdown()
    {
        _views.Clear();
        _receiversByMap.Clear();
        _desiredOverrides.Clear();
        _pvs.UpdateRadarOverrides(_desiredOverrides);
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // The ordinary idle case performs no global projectile/forcefield scans.
        if (_views.Count == 0)
        {
            if (_desiredOverrides.Count != 0)
            {
                _desiredOverrides.Clear();
                _pvs.UpdateRadarOverrides(_desiredOverrides);
            }
            _receiversByMap.Clear();
            return;
        }

        RefreshReceivers();
        _desiredOverrides.Clear();
        if (_receiversByMap.Count != 0)
        {
            var projectiles = EntityQueryEnumerator<ProjectileComponent, TransformComponent>();
            while (projectiles.MoveNext(out var uid, out var projectile, out var transform))
            {
                if (projectile.ShuttleNavProjectileInfo is not { Enabled: true })
                    continue;

                AddDesiredOverrides(uid, transform.MapID);
            }

            var forcefields = EntityQueryEnumerator<ForcefieldComponent, TransformComponent>();
            while (forcefields.MoveNext(out var uid, out _, out var transform))
            {
                AddDesiredOverrides(uid, transform.MapID);
            }
        }

        _pvs.UpdateRadarOverrides(_desiredOverrides);
    }

    private void OnUIOpened(BoundUIOpenedEvent args)
    {
        _views.Add(new RadarView(args.Entity, args.Actor, args.UiKey));
    }

    private void OnUIClosed(BoundUIClosedEvent args)
    {
        // One session may have several radar interfaces open at once.
        _views.Remove(new RadarView(args.Entity, args.Actor, args.UiKey));
    }

    private bool IsValidView(RadarView view)
    {
        return !TerminatingOrDeleted(view.Console) && !TerminatingOrDeleted(view.Actor) &&
               _ui.IsUiOpen(view.Console, view.Key, view.Actor);
    }

    private bool TryGetViewSession(RadarView view, [NotNullWhen(true)] out ICommonSession? session)
    {
        // A BUI can remain open on the entity across player detachment. Resolve the current
        // session instead of retaining a reference to the old one or forgetting the BUI.
        return _player.TryGetSessionByEntity(view.Actor, out session) &&
               session.Status != SessionStatus.Disconnected && session.AttachedEntity == view.Actor;
    }

    private bool TryGetViewMap(RadarView view, out MapId map)
    {
        map = MapId.Nullspace;
        // Use the map actually displayed by the BUI, not the physical map of the player.
        // This also preserves proxy consoles and moving/FTL grids.
        if (!_ui.TryGetUiState<BoundUserInterfaceState>(view.Console, view.Key, out var state))
            return false;

        var nav = state switch
        {
            NavBoundUserInterfaceState radar => radar.State,
            ShuttleBoundUserInterfaceState shuttle => shuttle.NavState,
            _ => null,
        };
        if (nav?.Coordinates is not { } coordinates || nav.Angle == null ||
            !TryGetEntity(coordinates.NetEntity, out var anchor) ||
            !TryComp(anchor, out TransformComponent? xform))
        {
            return false;
        }

        map = xform.MapID;
        return map != MapId.Nullspace;
    }

    private void RefreshReceivers()
    {
        foreach (var sessions in _receiversByMap.Values)
            sessions.Clear();

        _closedViews.Clear();
        foreach (var view in _views)
        {
            if (!IsValidView(view))
            {
                _closedViews.Add(view);
                continue;
            }

            if (!TryGetViewSession(view, out var session) || !TryGetViewMap(view, out var map))
                continue;

            if (!_receiversByMap.TryGetValue(map, out var sessions))
            {
                sessions = [];
                _receiversByMap.Add(map, sessions);
            }
            sessions.Add(session);
        }

        foreach (var view in _closedViews)
            _views.Remove(view);
        _closedViews.Clear();

        _unusedMaps.Clear();
        foreach (var (map, sessions) in _receiversByMap)
        {
            if (sessions.Count == 0)
                _unusedMaps.Add(map);
        }
        foreach (var map in _unusedMaps)
            _receiversByMap.Remove(map);
        _unusedMaps.Clear();
    }

    private void AddDesiredOverrides(EntityUid uid, MapId map)
    {
        if (!_receiversByMap.TryGetValue(map, out var sessions))
            return;

        foreach (var session in sessions)
            _desiredOverrides.Add(new SessionPvsEntry(uid, session));
    }

    public override void AddHitscan(MapCoordinates fromCoordinates, MapCoordinates toCoordinates, ShuttleNavHitscanInfo info)
    {
        if (!info.Enabled || _views.Count == 0)
            return;

        _hitscanReceivers.Clear();
        foreach (var view in _views)
        {
            if (IsValidView(view) && TryGetViewSession(view, out var session) &&
                TryGetViewMap(view, out var map) && map == fromCoordinates.MapId)
            {
                _hitscanReceivers.Add(session);
            }
        }

        if (_hitscanReceivers.Count == 0)
            return;

        var ev = new ShuttleNavInfoAddHitscanMessage(fromCoordinates, toCoordinates, info);
        foreach (var receiver in _hitscanReceivers)
            RaiseNetworkEvent(ev, receiver);
        _hitscanReceivers.Clear();
    }

    private readonly record struct RadarView(EntityUid Console, EntityUid Actor, Enum Key);
}
