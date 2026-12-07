// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.SS220.CCVars;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.SS220.Audio;

public sealed partial class SoundOcclusionSystem
{
    [Dependency] private IPlayerManager _player = default!;

    private EntityQuery<AcousticGridComponent> _acousticGridQuery;
    private EntityQuery<AcousticListenerComponent> _listenerQuery;
    private EntityQuery<AcousticSourceComponent> _sourceQuery;
    private EntityQuery<TransformComponent> _transformQuery;
    private EntityUid? _listenerEntity;
    private bool _propagationEnabled;
    private float _occlusionStrength;
    private Func<Entity<MapGridComponent>, Vector2i, bool> _hasFloor = default!;
    private Func<Entity<MapGridComponent>, AcousticGridComponent, Vector2i, Vector2i, float> _traceEdge = default!;

    private void InitializePropagation()
    {
        UpdatesOutsidePrediction = true;
        UpdatesAfter.Add(typeof(EyeSystem));
        UpdatesBefore.Add(typeof(Robust.Client.Audio.AudioSystem));
        _acousticGridQuery = GetEntityQuery<AcousticGridComponent>();
        _listenerQuery = GetEntityQuery<AcousticListenerComponent>();
        _sourceQuery = GetEntityQuery<AcousticSourceComponent>();
        _transformQuery = GetEntityQuery<TransformComponent>();
        _hasFloor = HasFloor;
        _traceEdge = TraceEdge;
        Subs.CVar(_configuration, CCVars220.AcousticPropagationEnabled, value => _propagationEnabled = value, true);
        Subs.CVar(_configuration, CCVars220.AcousticOcclusionStrength, value => _occlusionStrength = MathF.Max(0f, value), true);
        InitializeGeometryInvalidation();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var previous = _listenerEntity;
        _listenerEntity = _player.LocalEntity;
        if (previous != _listenerEntity && _listenerQuery.TryComp(previous, out var oldListener))
            ApplyEnvironment(oldListener, AcousticEnvironment.Open);

        if (_listenerEntity is not { } uid)
            return;

        UpdateAcoustics(uid, _audio.GetListenerCoordinates());
    }

    internal void UpdateAcoustics(EntityUid uid, MapCoordinates position)
    {
        _listenerEntity = uid;
        if (!_propagationEnabled || _maxRayLength <= 0f || _occlusionExemptions.IsIgnored(uid))
        {
            if (_listenerQuery.TryComp(uid, out var disabled))
            {
                disabled.FieldReady = false;
                disabled.LinkReady = false;
                ApplyEnvironment(disabled, AcousticEnvironment.Open);
            }
            return;
        }

        var listener = EnsureComp<AcousticListenerComponent>(uid);
        if (!_mapManager.TryFindGridAt(position, out var gridUid, out var gridComp))
        {
            listener.FieldReady = false;
            listener.LinkReady = false;
            ApplyEnvironment(listener, AcousticEnvironment.Open);
            return;
        }

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var geometry = EnsureComp<AcousticGridComponent>(gridUid);
        geometry.MapId = position.MapId;
        geometry.LocalToMap = _transform.GetWorldMatrix(gridUid);
        geometry.MapToLocal = _transform.GetInvWorldMatrix(gridUid);
        geometry.TileSize = gridComp.TileSize;
        var localPosition = Vector2.Transform(position.Position, geometry.MapToLocal);
        var cell = (localPosition / geometry.TileSize).Floored();
        if (listener.RayLength != _maxRayLength)
            InvalidateGeometry(geometry);
        listener.RayLength = _maxRayLength;
        PrepareGeometry(geometry, cell);
        if (!listener.FieldReady || listener.Grid != gridUid || listener.Revision != geometry.Revision || listener.Cell != cell)
        {
            listener.Grid = gridUid;
            ResetPropagation(listener, geometry, cell);
        }

        if (listener.Position != position)
            listener.LinkReady = false;
        listener.Position = position;
        listener.LocalPosition = localPosition;
        listener.TileSize = geometry.TileSize;
        var budget = RayBudgetPerFrame;
        if (!listener.LinkReady)
        {
            var center = Vector2.Transform(((Vector2) cell + new Vector2(0.5f)) * geometry.TileSize, geometry.LocalToMap);
            listener.LinkOcclusion = TraceOcclusion(position, center - position.Position, Vector2.Distance(center, position.Position), uid);
            listener.LinkReady = true;
            budget--;
        }

        var geometryBudget = Math.Min(GeometryRayBudget, budget);
        var remaining = geometryBudget;
        listener.LastNodeVisits = AdvancePropagation(grid, geometry, listener, _hasFloor, _traceEdge, ref remaining, NodeBudgetPerFrame);
        budget -= geometryBudget - remaining;
        ApplyEnvironment(listener, GetEnvironment(geometry, listener.Cell));
        UpdateSources(uid, listener, geometry, ref budget);
        listener.LastRayCount = RayBudgetPerFrame - budget;
    }

    private bool HasFloor(Entity<MapGridComponent> grid, Vector2i cell)
    {
        return !_map.GetTileRef(grid, cell).Tile.IsEmpty;
    }

    private float TraceEdge(Entity<MapGridComponent> grid, AcousticGridComponent geometry, Vector2i from, Vector2i to)
    {
        var start = Vector2.Transform(((Vector2) from + new Vector2(0.5f)) * geometry.TileSize, geometry.LocalToMap);
        var end = Vector2.Transform(((Vector2) to + new Vector2(0.5f)) * geometry.TileSize, geometry.LocalToMap);
        return TraceOcclusion(new MapCoordinates(start, geometry.MapId), end - start, Vector2.Distance(start, end), null);
    }

    private float GetOcclusion(MapCoordinates position, Vector2 delta, float distance, EntityUid? ignoredEntity)
    {
        if (_occlusionExemptions.IsIgnored(ignoredEntity) || _occlusionExemptions.IsIgnored(_listenerEntity))
            return 0f;

        if (!_propagationEnabled)
            return TraceOcclusion(position, delta, distance, ignoredEntity) * _occlusionStrength;
        if (_maxRayLength <= 0f)
            return 0f;

        var sourcePosition = new MapCoordinates(position.Position + delta, position.MapId);
        if (_listenerEntity is { } uid && _listenerQuery.TryComp(uid, out var listener) && listener.RayLength == _maxRayLength &&
            _acousticGridQuery.TryComp(listener.Grid, out var geometry) &&
            _sourceQuery.TryComp(ignoredEntity, out var source) &&
            IsSourceCurrent(uid, listener, geometry, source, position, sourcePosition))
            return ResolveOcclusion(listener, source, distance) * _occlusionStrength;

        return TraceOcclusion(position, delta, distance, ignoredEntity) * _occlusionStrength;
    }

    internal static bool IsSourceCurrent(EntityUid listenerUid, AcousticListenerComponent listener, AcousticGridComponent geometry,
        AcousticSourceComponent source, MapCoordinates listenerPosition, MapCoordinates sourcePosition)
    {
        return listener.FieldReady && listener.LinkReady && !geometry.GeometryDirty && listener.Revision == geometry.Revision &&
            source.Listener == listenerUid && source.Generation == listener.Generation && source.Revision == geometry.Revision &&
            source.Position == sourcePosition && source.ListenerPosition == listenerPosition && listener.Position == listenerPosition;
    }

    private void UpdateSources(EntityUid listenerUid, AcousticListenerComponent listener, AcousticGridComponent geometry, ref int budget)
    {
        var query = EntityQueryEnumerator<AudioComponent, TransformComponent>();
        var index = 0;
        var cursor = 0;
        var exhausted = false;
        while (query.MoveNext(out var uid, out var audio, out var transform))
        {
            var ordinal = index++;
            if (audio.Global || (audio.Flags & (AudioFlags.NoOcclusion | AudioFlags.GridAudio)) != 0 ||
                _occlusionExemptions.IsIgnored(transform.ParentUid))
            {
                if (listener.Auxiliary != null && audio.Auxiliary == listener.Auxiliary)
                    _audio.SetAuxiliary(uid, audio, null);
                continue;
            }

            var sourceUid = transform.ParentUid;
            var sourcePosition = new MapCoordinates(_transform.GetWorldPosition(uid), transform.MapID);
            var sameGrid = _transformQuery.TryComp(sourceUid, out var parent) && parent.GridUid == listener.Grid;
            var inRange = sameGrid && sourcePosition.MapId == listener.Position.MapId &&
                Vector2.DistanceSquared(sourcePosition.Position, listener.Position.Position) <=
                MathF.Min(_maxRayLength * _maxRayLength, audio.MaxDistance * audio.MaxDistance);
            _sourceQuery.TryComp(sourceUid, out var source);
            var valid = inRange && source != null &&
                IsSourceCurrent(listenerUid, listener, geometry, source, listener.Position, sourcePosition);
            if (inRange && !valid && ordinal >= listener.SourceCursor && !exhausted)
            {
                var neighbourLinks = _occlusionQuery.HasComp(sourceUid) &&
                    _bodyQuery.TryComp(sourceUid, out var body) && body.CanCollide ? Neighbours.Length : 0;
                var rays = 2 + neighbourLinks;
                if (budget < rays)
                {
                    exhausted = true;
                    cursor = ordinal;
                }
                else
                {
                    source ??= EnsureComp<AcousticSourceComponent>(sourceUid);
                    var localPosition = Vector2.Transform(sourcePosition.Position, geometry.MapToLocal);
                    var sourceCell = (localPosition / geometry.TileSize).Floored();
                    var center = Vector2.Transform(((Vector2) sourceCell + new Vector2(0.5f)) * geometry.TileSize, geometry.LocalToMap);
                    source.DirectOcclusion = TraceOcclusion(listener.Position, sourcePosition.Position - listener.Position.Position,
                        Vector2.Distance(sourcePosition.Position, listener.Position.Position), sourceUid);
                    source.LinkOcclusion = TraceOcclusion(sourcePosition, center - sourcePosition.Position,
                        Vector2.Distance(sourcePosition.Position, center), sourceUid);
                    source.NeighbourLinkCount = neighbourLinks;
                    for (var i = 0; i < neighbourLinks; i++)
                    {
                        var linkCell = sourceCell + Neighbours[i];
                        var linkCenter = Vector2.Transform(((Vector2) linkCell + new Vector2(0.5f)) * geometry.TileSize, geometry.LocalToMap);
                        var linkDistance = Vector2.Distance(sourcePosition.Position, linkCenter);
                        var linkOcclusion = TraceOcclusion(sourcePosition, linkCenter - sourcePosition.Position, linkDistance, sourceUid);
                        source.NeighbourLinks[i] = (FieldIndex(listener, linkCell), linkOcclusion, linkDistance);
                    }
                    budget -= rays;
                    source.Listener = listenerUid;
                    source.Generation = listener.Generation;
                    source.Revision = geometry.Revision;
                    source.Position = sourcePosition;
                    source.ListenerPosition = listener.Position;
                    source.LinkDistance = Vector2.Distance(sourcePosition.Position, center);
                    source.Cell = FieldIndex(listener, sourceCell);
                    valid = true;
                }
            }

            // Auxiliary sends do not inherit the engine's direct occlusion filter.
            // Never let a pristine reverb send bypass a wall or a closed door.
            var auxiliary = valid && source!.DirectOcclusion <= 0.01f && listener.Environment != AcousticEnvironment.Open
                ? listener.Auxiliary : null;
            if (audio.Auxiliary == listener.Auxiliary || audio.Auxiliary == null)
            {
                if (audio.Auxiliary != auxiliary)
                    _audio.SetAuxiliary(uid, audio, auxiliary);
            }
        }

        listener.SourceCursor = exhausted ? cursor : 0;
    }
}
