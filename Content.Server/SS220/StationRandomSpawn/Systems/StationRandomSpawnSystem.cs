// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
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
    [Dependency] private StationSystem _stations = default!;

    /// <summary>
    /// Spawns a single entity on a randomly selected clear station tile. For a batch, prepare candidates once
    /// with <see cref="TryGetSpawnTiles"/> and reuse the overload taking that list instead of rescanning grids.
    /// Raises <see cref="StationRandomSpawnAttemptEvent"/> before placement and never falls back to another station.
    /// </summary>
    public bool TrySpawnOnStation(Entity<StationDataComponent?> station, EntProtoId prototype,
        [NotNullWhen(true)] out EntityUid? spawned)
    {
        spawned = null;
        return TryGetSpawnTiles(station, out var candidates) &&
            TrySpawnOnStation(station, prototype, candidates, out spawned);
    }

    /// <summary>
    /// Collects non-space floor tiles once for a station batch, uniformly across its grids.
    /// The returned list is only a snapshot: placement rechecks station membership, flooring and obstacles.
    /// </summary>
    public bool TryGetSpawnTiles(Entity<StationDataComponent?> station, out List<TileRef> candidates)
    {
        candidates = [];
        if (!Resolve(station.Owner, ref station.Comp, false) || !HasComp<StationEventEligibleComponent>(station))
            return false;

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

        return candidates.Count > 0;
    }

    /// <summary>
    /// Reuses a prepared batch's candidates without rescanning the station. Rejected tiles are removed;
    /// accepted tiles remain eligible for later attempts, subject to fresh clearance and membership checks.
    /// Raises <see cref="StationRandomSpawnAttemptEvent"/> and revalidates the tile after its handlers run.
    /// </summary>
    /// <remarks>
    /// The caller owns this mutable list and must not share it between unrelated batches or prototypes.
    /// Clearance is checked for the tile, not for arbitrary large prototype-specific physics footprints.
    /// </remarks>
    public bool TrySpawnOnStation(Entity<StationDataComponent?> station, EntProtoId prototype,
        List<TileRef> candidates, [NotNullWhen(true)] out EntityUid? spawned)
    {
        spawned = null;
        if (!Resolve(station.Owner, ref station.Comp, false) || !HasComp<StationEventEligibleComponent>(station))
            return false;

        while (candidates.Count > 0)
        {
            var index = _random.Next(candidates.Count);
            var tile = candidates[index];
            candidates[index] = candidates[^1];
            candidates.RemoveAt(candidates.Count - 1);

            if (!TryGetSpawnCoordinates((station.Owner, station.Comp), tile, out var coordinates))
                continue;

            var attempt = new StationRandomSpawnAttemptEvent(prototype, coordinates);
            RaiseLocalEvent(station, ref attempt);
            if (attempt.Cancelled)
                continue;

            if (!TryGetSpawnCoordinates((station.Owner, station.Comp), tile, out coordinates))
                continue;

            candidates.Add(tile);
            spawned = Spawn(prototype, coordinates);
            return true;
        }

        return false;
    }

    /// <summary>Revalidates a snapshot tile against the current station membership, floor and collisions.</summary>
    private bool TryGetSpawnCoordinates(Entity<StationDataComponent> station, TileRef tile,
        out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (station.Comp.Deleted || !HasComp<StationEventEligibleComponent>(station))
            return false;

        if (!TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return false;

        if (_stations.GetOwningStation(tile.GridUid) != station.Owner)
            return false;

        var currentTile = _map.GetTileRef(tile.GridUid, grid, tile.GridIndices);
        if (_turf.IsSpace(currentTile) ||
            _turf.IsTileBlocked(currentTile, CollisionGroup.MobMask | CollisionGroup.InteractImpassable,
                minIntersectionArea: 0f))
            return false;

        coordinates = _map.GridTileToLocal(tile.GridUid, grid, tile.GridIndices);
        return true;
    }
}
