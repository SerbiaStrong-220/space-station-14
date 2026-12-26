// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Shared.SS220.Teleport.Systems;

public sealed partial class SharedTeleportSystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;

    private const int ScramAttempts = 40;

    /// <summary>
    /// Randomly relocates the target on the server. Releases grabs, pulls, grappling
    /// joints and buckles only after finding an unobstructed, non-space destination.
    /// </summary>
    /// <param name="target">Entity to move.</param>
    /// <param name="radius">Minimum (X) and maximum (Y) distance in tiles.</param>
    /// <returns>True only after moving the target. Clients and failed searches return false.</returns>
    public bool TryScram(EntityUid target, Vector2 radius)
    {
        if (_net.IsClient || TerminatingOrDeleted(target) || !TryComp<PhysicsComponent>(target, out var physics))
            return false;

        if (SelectRandomTileInRange(target, radius, (CollisionGroup)physics.CollisionMask) is not { } destination)
            return false;

        ReleaseTeleportTarget(target);
        _transform.SetCoordinates(target, destination);
        return true;
    }

    private void ReleaseTeleportTarget(EntityUid target)
    {
        StopTeleportRelationships(target);
        if (TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((target, buckle), target);
    }

    private EntityCoordinates? SelectRandomTileInRange(EntityUid target, Vector2 radius, CollisionGroup mask)
    {
        var origin = Transform(target).Coordinates;
        for (var i = 0; i < ScramAttempts; i++)
        {
            // Favor the outer radius first, then narrow the search on small grids.
            var distance = (radius.Y - radius.X) * MathF.Sqrt(_random.NextFloat()) * (1 - (float)i / ScramAttempts) + radius.X;
            var candidate = origin.Offset(_random.NextAngle().ToVec() * distance);

            if (!_turf.TryGetTileRef(candidate, out var tileRef)
                || _turf.IsSpace(tileRef.Value)
                || _turf.IsTileBlocked(tileRef.Value, mask))
                continue;

            // Unbuckling can change the parent, so resolve the destination against its grid first.
            return _transform.ToCoordinates(tileRef.Value.GridUid, _transform.ToMapCoordinates(candidate));
        }

        return null;
    }
}
