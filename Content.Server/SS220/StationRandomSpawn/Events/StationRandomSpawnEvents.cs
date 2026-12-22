// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.StationRandomSpawn.Events;

/// <summary>
/// Raised on the station before spawning at a clear candidate tile.
/// Cancelling rejects this candidate; the system continues looking for another tile.
/// </summary>
/// <param name="Prototype">Requested entity prototype; not spawned until the attempt is accepted.</param>
/// <param name="Coordinates">Clear tile-center position on one of the station's grids.</param>
/// <param name="Cancelled">Set true to reject this tile, without stopping the search of other candidates.</param>
[ByRefEvent]
public record struct StationRandomSpawnAttemptEvent(EntProtoId Prototype, EntityCoordinates Coordinates, bool Cancelled = false);
