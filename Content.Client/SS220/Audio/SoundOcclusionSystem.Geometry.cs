// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.SS220.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Client.SS220.Audio;

public sealed partial class SoundOcclusionSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private EntityQuery<FixturesComponent> _fixturesQuery;
    private EntityQuery<PhysicsComponent> _bodyQuery;
    private EntityQuery<MapGridComponent> _gridQuery;

    private void InitializeGeometryInvalidation()
    {
        _fixturesQuery = GetEntityQuery<FixturesComponent>();
        _bodyQuery = GetEntityQuery<PhysicsComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        SubscribeLocalEvent<CollisionChangeEvent>(OnCollisionChanged);
        SubscribeLocalEvent<CollisionLayerChangeEvent>(OnCollisionLayerChanged);
        SubscribeLocalEvent<SoundOcclusionComponent, ComponentStartup>(OnBarrierStartup);
        SubscribeLocalEvent<SoundOcclusionComponent, ComponentShutdown>(OnBarrierShutdown);
        SubscribeLocalEvent<SoundOcclusionComponent, MoveEvent>(OnBarrierMoved);
        SubscribeLocalEvent<SoundOcclusionComponent, AfterAutoHandleStateEvent>(OnBarrierState);
        SubscribeLocalEvent<IgnoreSoundOcclusionComponent, ComponentStartup>(OnExemptionStartup);
        SubscribeLocalEvent<IgnoreSoundOcclusionComponent, ComponentShutdown>(OnExemptionShutdown);
        SubscribeLocalEvent<AcousticGridComponent, TileChangedEvent>(OnTilesChanged);
        SubscribeLocalEvent<AcousticGridComponent, MoveEvent>(OnCachedGridMoved);
        _transform.OnGlobalMoveEvent += OnUncachedGridMoved;
    }

    private void OnExemptionStartup(Entity<IgnoreSoundOcclusionComponent> entity, ref ComponentStartup args) => InvalidateExemptions();
    private void OnExemptionShutdown(Entity<IgnoreSoundOcclusionComponent> entity, ref ComponentShutdown args) => InvalidateExemptions();

    private void InvalidateExemptions()
    {
        // Map/grid exemptions can affect every cached ray, including paths crossing neighbouring grids.
        var query = EntityQueryEnumerator<AcousticGridComponent>();
        while (query.MoveNext(out _, out var geometry))
            InvalidateGeometry(geometry);
    }

    private void ShutdownGeometryInvalidation()
    {
        _transform.OnGlobalMoveEvent -= OnUncachedGridMoved;
    }

    private void OnCachedGridMoved(Entity<AcousticGridComponent> entity, ref MoveEvent args)
    {
        if (_gridQuery.TryComp(entity, out var grid))
            OnGridMoved((entity.Owner, grid), ref args);
    }

    private void OnUncachedGridMoved(ref MoveEvent args)
    {
        // Cached grids were already handled by the directed event; ordinary moving mobs stop here.
        if (!_gridQuery.TryComp(args.Sender, out var grid) || _acousticGridQuery.HasComp(args.Sender))
            return;

        OnGridMoved((args.Sender, grid), ref args);
    }

    private void OnCollisionChanged(ref CollisionChangeEvent args)
    {
        if ((args.Body.CollisionLayer & _audio.OcclusionCollisionMask) != 0 || _occlusionQuery.HasComp(args.BodyUid))
            InvalidateBarrier(args.BodyUid);
    }

    private void OnCollisionLayerChanged(ref CollisionLayerChangeEvent args) => InvalidateBarrier(args.Body.Owner);

    private void OnBarrierStartup(Entity<SoundOcclusionComponent> entity, ref ComponentStartup args) => InvalidateBarrier(entity);
    private void OnBarrierShutdown(Entity<SoundOcclusionComponent> entity, ref ComponentShutdown args) => InvalidateBarrier(entity);
    private void OnBarrierState(Entity<SoundOcclusionComponent> entity, ref AfterAutoHandleStateEvent args) => InvalidateBarrier(entity);

    private void OnBarrierMoved(Entity<SoundOcclusionComponent> entity, ref MoveEvent args)
    {
        InvalidateBarrier(entity);
        if (!_fixturesQuery.TryComp(entity, out var fixtures) || !TryGetPreviousTransform(ref args, out var map, out var matrix))
            return;

        var previousBounds = new Box2(matrix.Translation, matrix.Translation);
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                var bounds = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, child);
                previousBounds = previousBounds.Union(matrix.TransformBox(bounds));
            }
        }
        InvalidateBounds(map, previousBounds);
    }

    private void OnTilesChanged(Entity<AcousticGridComponent> entity, ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            var local = change.GridIndices - entity.Comp.Origin;
            if (local.X < 0 || local.Y < 0 || local.X >= AcousticGridComponent.CacheSize || local.Y >= AcousticGridComponent.CacheSize)
                continue;

            InvalidateGeometry(entity.Comp);
            return;
        }
    }

    private void OnGridMoved(Entity<MapGridComponent> entity, ref MoveEvent args)
    {
        var currentMatrix = _transform.GetWorldMatrix(entity);
        var currentMap = args.Component.MapID;
        var currentBounds = currentMatrix.TransformBox(entity.Comp.LocalAABB);
        var hasPrevious = TryGetPreviousTransform(ref args, out var previousMap, out var previousMatrix);
        var previousBounds = hasPrevious ? previousMatrix.TransformBox(entity.Comp.LocalAABB) : default;

        var query = EntityQueryEnumerator<AcousticGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var geometry, out var transform))
        {
            if (!geometry.CacheReady)
                continue;

            var localBounds = new Box2((Vector2) geometry.Origin * geometry.TileSize,
                ((Vector2) geometry.Origin + new Vector2(AcousticGridComponent.CacheSize)) * geometry.TileSize);
            if (uid != entity.Owner)
            {
                var bounds = geometry.LocalToMap.TransformBox(localBounds);
                var entered = currentMap != MapId.Nullspace && transform.MapID == currentMap && currentBounds.Intersects(bounds);
                var exited = hasPrevious && transform.MapID == previousMap && previousBounds.Intersects(bounds);
                if (entered || exited)
                    InvalidateGeometry(geometry);
                continue;
            }

            // Detach/delete transitions have no destination map; retain no field from the old domain.
            if (currentMap == MapId.Nullspace || !hasPrevious || previousMap != currentMap)
            {
                InvalidateGeometry(geometry);
                continue;
            }

            // Local topology survives movement in empty space, but not entering OR leaving a nearby grid.
            var region = currentMatrix.TransformBox(localBounds).Union(previousMatrix.TransformBox(localBounds));
            var state = (Owner: uid, OtherGrid: false);
            _mapManager.FindGridsIntersecting(currentMap, region, ref state,
                static (EntityUid grid, MapGridComponent _, ref (EntityUid Owner, bool OtherGrid) state) =>
                {
                    if (grid == state.Owner)
                        return true;
                    state.OtherGrid = true;
                    return false;
                }, approx: true, includeMap: false);
            if (state.OtherGrid)
                InvalidateGeometry(geometry);
        }
    }

    private bool TryGetPreviousTransform(ref MoveEvent args, out MapId map, out Matrix3x2 matrix)
    {
        // A move from/to nullspace legitimately has an invalid parent. It is not convertible EntityCoordinates.
        map = MapId.Nullspace;
        matrix = default;
        if (!_transformQuery.TryComp(args.OldPosition.EntityId, out var parent) || parent.MapID == MapId.Nullspace)
            return false;

        map = parent.MapID;
        matrix = Matrix3x2.CreateRotation((float) args.OldRotation.Theta) *
            Matrix3x2.CreateTranslation(args.OldPosition.Position) * _transform.GetWorldMatrix(args.OldPosition.EntityId);
        return true;
    }

    private void InvalidateBarrier(EntityUid uid)
    {
        if (!_transformQuery.TryComp(uid, out var transform) || !_fixturesQuery.TryComp(uid, out var fixtures) ||
            !_bodyQuery.TryComp(uid, out var body))
            return;

        InvalidateBounds(transform.MapID, _physics.GetWorldAABB(uid, fixtures, body, transform));
    }

    private void InvalidateBounds(MapId map, Box2 obstacle)
    {
        var query = EntityQueryEnumerator<AcousticGridComponent, TransformComponent>();
        while (query.MoveNext(out _, out var geometry, out var transform))
        {
            if (!geometry.CacheReady || transform.MapID != map)
                continue;

            var local = new Box2((Vector2) geometry.Origin * geometry.TileSize,
                ((Vector2) geometry.Origin + new Vector2(AcousticGridComponent.CacheSize)) * geometry.TileSize);
            if (geometry.LocalToMap.TransformBox(local).Intersects(obstacle))
                InvalidateGeometry(geometry, geometry.MapToLocal.TransformBox(obstacle));
        }
    }
}
