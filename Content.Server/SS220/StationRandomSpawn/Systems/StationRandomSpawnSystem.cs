// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.Station.Components;
using Content.Server.SS220.StationRandomSpawn.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.SS220.StationRandomSpawn.Systems;

/// <summary>
/// Places requested entity prototypes on clear floor tiles belonging to a specified event-eligible station.
/// The caller owns scheduling and prototype selection; this system owns station membership and placement checks.
/// </summary>
public sealed partial class StationRandomSpawnSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    /// Samples the station's non-space floor tiles without replacement, uniformly across its grids.
    /// Rejects tiles blocked by walls, machines or interaction obstacles, then raises
    /// <see cref="StationRandomSpawnAttemptEvent"/> on the station before spawning at the tile center.
    /// </summary>
    /// <param name="station">Station with StationData and StationEventEligible; resolves StationData if omitted.</param>
    /// <param name="prototype">Registered prototype to spawn. It must be suitable for placement at a tile center.</param>
    /// <param name="spawned">Created entity on success; null when no placement is possible.</param>
    /// <returns>False for a missing/ineligible station or if every candidate is blocked or vetoed.</returns>
    /// <remarks>
    /// Never falls back to another station or arbitrary map coordinates. A veto rejects only that candidate.
    /// Clearance is checked for the tile, not for arbitrary large prototype-specific physics footprints.
    /// </remarks>
    public bool TrySpawnOnStation(Entity<StationDataComponent?> station, EntProtoId prototype,
        [NotNullWhen(true)] out EntityUid? spawned)
    {
        spawned = null;
        if (!Resolve(station.Owner, ref station.Comp, false) || !HasComp<StationEventEligibleComponent>(station))
            return false;

        var candidates = new List<TileRef>();
        foreach (var grid in station.Comp.Grids)
        {
            if (!TryComp<MapGridComponent>(grid, out var gridComp))
                continue;

            foreach (var tile in _map.GetAllTiles(grid, gridComp))
            {
                if (!_turf.IsSpace(tile))
                    candidates.Add(tile);
            }
        }

        // Sampling without replacement is uniform across tiles, including stations with multiple grids.
        while (candidates.Count > 0)
        {
            var index = _random.Next(candidates.Count);
            var tile = candidates[index];
            candidates[index] = candidates[^1];
            candidates.RemoveAt(candidates.Count - 1);

            if (_turf.IsTileBlocked(tile, CollisionGroup.MobMask | CollisionGroup.InteractImpassable,
                    minIntersectionArea: 0f))
                continue;

            var coordinates = _map.GridTileToLocal(tile.GridUid, Comp<MapGridComponent>(tile.GridUid), tile.GridIndices);
            var attempt = new StationRandomSpawnAttemptEvent(prototype, coordinates);
            RaiseLocalEvent(station, ref attempt);
            if (attempt.Cancelled)
                continue;

            spawned = Spawn(prototype, coordinates);
            return true;
        }

        return false;
    }
}
