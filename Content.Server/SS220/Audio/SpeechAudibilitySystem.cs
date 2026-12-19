// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Ghost;
using Content.Shared.Physics;
using Content.Shared.SS220.Audio;
using Content.Shared.SS220.CCVars;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Audio;

/// <summary>
/// Server-authoritative audibility of local speech. Independent of TTS providers and client volume settings.
/// </summary>
public sealed partial class SpeechAudibilitySystem : EntitySystem
{
    [Dependency] private SharedSoundOcclusionSystem _occlusionExemptions = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IMapManager _mapManager = default!;
    [Dependency] private SharedMapSystem _map = default!;

    // Express material transmission as extra distance before speech becomes unintelligible.
    private const float SpeechLossDistance = 6.25f;
    private float _strength;
    private float _rangeMultiplier;
    private float _roomRange;

    private static readonly Vector2i[] Neighbours =
    [
        new(1, 0), new(0, 1), new(-1, 0), new(0, -1),
        new(1, 1), new(-1, 1), new(-1, -1), new(1, -1),
    ];

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_configuration, CCVars220.AcousticSpeechOcclusionStrength, value => _strength = MathF.Max(0f, value), true);
        Subs.CVar(_configuration, CCVars220.AcousticRangeMultiplier, value => _rangeMultiplier = MathF.Max(1f, value), true);
        Subs.CVar(_configuration, CCVars220.AcousticRoomSpeechRange, value => _roomRange = MathF.Max(0f, value), true);
    }

    public float RangeMultiplier => _rangeMultiplier;

    public float RoomRange => _roomRange;

    /// <summary>
    /// Checks whether local speech is intelligible through material barriers or a nearby open route.
    /// Ghost hearing and the speaker's own feedback retain their existing behaviour.
    /// </summary>
    public bool CanHear(EntityUid source, EntityUid listener, float range, bool allowRoomRange = false)
    {
        if (source == listener || TryComp<GhostHearingComponent>(listener, out var ghost) && ghost.IsEnabled)
            return true;
        if (!TryComp(source, out TransformComponent? sourceTransform) ||
            !TryComp(listener, out TransformComponent? listenerTransform) ||
            sourceTransform.MapID == MapId.Nullspace || sourceTransform.MapID != listenerTransform.MapID)
            return false;

        var start = _transform.GetWorldPosition(sourceTransform);
        var end = _transform.GetWorldPosition(listenerTransform);
        var distance = Vector2.Distance(start, end);
        var maximumRange = allowRoomRange ? MathF.Max(range, _roomRange) : range;
        if (distance > maximumRange)
            return false;

        var map = sourceTransform.MapID;
        var loss = TraceSpeechLoss(map, start, end, source, listener);
        if (distance + loss <= range)
            return true;

        if (!_mapManager.TryFindGridAt(new MapCoordinates(start, map), out var gridUid, out var gridComp) ||
            !_mapManager.TryFindGridAt(new MapCoordinates(end, map), out var listenerGrid, out _) || listenerGrid != gridUid)
            return false;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        if (distance <= range && HasAudibleRoute(grid, map, start, end, source, listener, range))
            return true;

        return allowRoomRange && _roomRange > range &&
            HasAudibleRoute(grid, map, start, end, source, listener, _roomRange, clearOnly: true);
    }

    private bool HasAudibleRoute(Entity<MapGridComponent> grid, MapId map, Vector2 start, Vector2 end,
        EntityUid source, EntityUid listener, float range, bool clearOnly = false)
    {
        var toLocal = _transform.GetInvWorldMatrix(grid);
        var toWorld = _transform.GetWorldMatrix(grid);
        var tileSize = grid.Comp.TileSize;
        var startCell = (Vector2.Transform(start, toLocal) / tileSize).Floored();
        var endCell = (Vector2.Transform(end, toLocal) / tileSize).Floored();
        var startCenter = Vector2.Transform(((Vector2) startCell + new Vector2(0.5f)) * tileSize, toWorld);
        var endCenter = Vector2.Transform(((Vector2) endCell + new Vector2(0.5f)) * tileSize, toWorld);
        var endpointLoss = TraceSpeechLoss(map, start, startCenter, source, listener) +
            TraceSpeechLoss(map, endCenter, end, source, listener);
        if (clearOnly && endpointLoss > 0f)
            return false;
        var endpointCost = Vector2.Distance(start, startCenter) + Vector2.Distance(end, endCenter) + endpointLoss;
        if (endpointCost > range || _map.GetTileRef(grid, startCell).Tile.IsEmpty || _map.GetTileRef(grid, endCell).Tile.IsEmpty)
            return false;

        // Search only for a spoken message beyond its direct-route range or behind an obstacle, never per frame.
        var costs = new Dictionary<Vector2i, float> { [startCell] = endpointCost };
        var frontier = new System.Collections.Generic.PriorityQueue<(Vector2i Cell, float Cost), float>();
        frontier.Enqueue((startCell, endpointCost), endpointCost);
        while (frontier.TryDequeue(out var current, out _))
        {
            if (current.Cost > costs[current.Cell])
                continue;
            if (current.Cell == endCell)
                return true;

            var position = Vector2.Transform(((Vector2) current.Cell + new Vector2(0.5f)) * tileSize, toWorld);
            foreach (var direction in Neighbours)
            {
                var next = current.Cell + direction;
                if (_map.GetTileRef(grid, next).Tile.IsEmpty)
                    continue;
                if (direction.X != 0 && direction.Y != 0 &&
                    (_map.GetTileRef(grid, current.Cell + new Vector2i(direction.X, 0)).Tile.IsEmpty ||
                     _map.GetTileRef(grid, current.Cell + new Vector2i(0, direction.Y)).Tile.IsEmpty))
                    continue;
                var nextPosition = Vector2.Transform(((Vector2) next + new Vector2(0.5f)) * tileSize, toWorld);
                var cost = current.Cost + Vector2.Distance(position, nextPosition);
                var estimate = Vector2.Distance(nextPosition, endCenter);
                if (cost + estimate > range || costs.TryGetValue(next, out var previous) && cost >= previous)
                    continue;

                var obstacleLoss = TraceSpeechLoss(map, position, nextPosition, source, listener);
                if (clearOnly && obstacleLoss > 0f)
                    continue;
                cost += obstacleLoss;
                if (cost + estimate > range || costs.TryGetValue(next, out previous) && cost >= previous)
                    continue;

                costs[next] = cost;
                frontier.Enqueue((next, cost), cost + estimate);
            }
        }

        return false;
    }

    private float TraceSpeechLoss(MapId map, Vector2 start, Vector2 end, EntityUid source, EntityUid listener)
    {
        var delta = end - start;
        var distance = delta.Length();
        if (distance <= 0.1f || _strength == 0f || _occlusionExemptions.IsIgnored(source) || _occlusionExemptions.IsIgnored(listener))
            return 0f;

        var ray = new CollisionRay(start, delta / distance, int.MaxValue);
        var state = (System: this, Source: source, Listener: listener);
        var loss = 0f;
        var visited = new HashSet<EntityUid>();
        foreach (var hit in _physics.IntersectRayWithPredicate(map, ray, state,
                     static (entity, query) => query.System.IgnoreSpeechObstacle(entity, query.Source, query.Listener),
                     distance, returnOnFirstHit: false))
        {
            if (!visited.Add(hit.HitEntity))
                continue;

            var bounds = _physics.GetWorldAABB(hit.HitEntity);
            var reverse = new Ray(end + ray.Direction * bounds.Size.Length() * 2f, -ray.Direction);
            if (!reverse.Intersects(bounds, out _, out var exit))
                continue;

            var entryDistance = MathF.Max(0f, Vector2.Dot(hit.HitPos - start, ray.Direction));
            var exitDistance = MathF.Min(distance, Vector2.Dot(exit - start, ray.Direction));
            var coefficient = TryComp<SoundOcclusionComponent>(hit.HitEntity, out var material) ? material.OcclusionPerMeter : 1f;
            loss += MathF.Max(0f, exitDistance - entryDistance) * coefficient * _strength * SpeechLossDistance;
        }

        return loss;
    }

    private bool IgnoreSpeechObstacle(EntityUid uid, EntityUid source, EntityUid listener)
    {
        if (uid == source || uid == listener || _occlusionExemptions.IsIgnored(uid) || !TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide)
            return true;

        return !HasComp<SoundOcclusionComponent>(uid) && (body.CollisionLayer & (int) CollisionGroup.Impassable) == 0;
    }
}
