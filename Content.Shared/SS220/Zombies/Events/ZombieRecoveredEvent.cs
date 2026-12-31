// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Zombies.Events;

/// <summary>
/// Directed event raised on the recovered body after successful medical treatment.
/// Systems may restore abilities suppressed during zombification.
/// </summary>
[ByRefEvent]
public readonly record struct ZombieRecoveredEvent;
