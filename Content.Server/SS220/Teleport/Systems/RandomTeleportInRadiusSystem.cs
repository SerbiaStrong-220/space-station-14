// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Teleport.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.SS220.Teleport;
using Content.Shared.SS220.Teleport.Components;
using Content.Shared.SS220.Teleport.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server.SS220.Teleport.Systems;

/// <summary>
/// Selects a random unblocked floor tile using a base radius that other systems can modify.
/// </summary>
public sealed partial class RandomTeleportInRadiusSystem : EntitySystem
{
    [Dependency] private SharedTeleportSystem _teleport = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RandomTeleportInRadiusComponent, TeleportRequestEvent>(OnTeleportRequest);
    }

    private void OnTeleportRequest(Entity<RandomTeleportInRadiusComponent> ent, ref TeleportRequestEvent args)
    {
        if (args.Handled || ent.Comp.Teleporting)
            return;

        // Impact damage may have queued the first hit for deletion before this request.
        if (TerminatingOrDeleted(ent) ||
            TryComp<DeleteTeleporterOnUseComponent>(ent, out var uses) && uses.RemainingUses <= 0)
            return;

        ent.Comp.Teleporting = true;
        try
        {
            if (!TryGetDestination(ent, args, out var destination))
                return;

            args.Handled = _teleport.TryTeleport(ent, args.Target, destination, args.PreserveUses, unbuckle: true);
        }
        finally
        {
            ent.Comp.Teleporting = false;
        }
    }

    private bool TryGetDestination(
        Entity<RandomTeleportInRadiusComponent> teleporter,
        TeleportRequestEvent request,
        out EntityCoordinates destination)
    {
        destination = EntityCoordinates.Invalid;
        var minRadius = request.FixedDistance ?? teleporter.Comp.MinRadius;
        var radius = request.FixedDistance ?? teleporter.Comp.Radius;
        if (request.FixedDistance == null)
        {
            var modifier = new TryModifyRadiusEvent(request.Target, request.User, radius);
            RaiseLocalEvent(teleporter, ref modifier);
            radius = modifier.Radius;
        }

        if (!float.IsFinite(radius) || radius <= 0 || radius < minRadius)
            return false;

        if (!TryComp(request.Target, out TransformComponent? xform) ||
            !TryComp<MapGridComponent>(xform.GridUid, out var grid))
            return false;

        var gridUid = xform.GridUid.Value;
        var gridXform = Transform(gridUid);
        var originTile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var center = _map.GridTileToLocal(gridUid, grid, originTile);
        // Keep the offset within the tile so a one-tile bite moves exactly one tile.
        var offset = _transform.WithEntityId(xform.Coordinates, gridUid).Position - center.Position;
        var area = new Circle(center.Position, radius);
        var count = 0;
        foreach (var tile in _map.GetLocalTilesIntersecting(gridUid, grid, area))
        {
            if (tile.GridIndices == originTile || _turf.IsSpace(tile))
                continue;

            var candidate = _map.GridTileToLocal(gridUid, grid, tile.GridIndices);
            var distanceSquared = (candidate.Position - center.Position).LengthSquared();
            if (distanceSquared < minRadius * minRadius)
                continue;

            if (_turf.IsTileBlocked(gridUid, tile.GridIndices, CollisionGroup.MobMask, grid, gridXform))
                continue;

            // Reservoir sampling keeps every valid tile equally likely without allocating a list.
            if (_random.Next(++count) == 0)
                destination = candidate.Offset(offset);
        }

        return count > 0;
    }
}
