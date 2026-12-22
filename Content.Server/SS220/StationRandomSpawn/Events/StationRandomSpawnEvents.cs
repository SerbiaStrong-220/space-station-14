// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.StationRandomSpawn.Events;

/// <summary>
/// Raised on the station before spawning at a clear candidate tile.
/// Cancelling rejects this candidate; the system continues looking for another tile.
/// </summary>
[ByRefEvent]
public record struct StationRandomSpawnAttemptEvent(EntProtoId Prototype, EntityCoordinates Coordinates, bool Cancelled = false);
