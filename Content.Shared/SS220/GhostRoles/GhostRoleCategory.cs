// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.GhostRoles;

/// <summary>
/// Categories used to browse ghost roles independently of role requirements.
/// </summary>
[Serializable, NetSerializable]
public enum GhostRoleCategory
{
    Other,
    Antagonist,
    Fauna,
    StationAnimal,
    Crew,
    CentralCommand,
    Event,
}
