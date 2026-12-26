// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Teleport.Triggers;

/// <summary>
/// Requests teleportation of the eater after a nonempty portion of this entity is ingested.
/// </summary>
[RegisterComponent]
public sealed partial class IngestedTeleportTriggerComponent : Component, ISerializationHooks
{
    /// <summary>Fixed distance in tiles per bite, independent of produce potency.</summary>
    [DataField(required: true)]
    public int Distance;

    /// <summary>Runtime state during the synchronous teleport request for a bite.</summary>
    public bool InProgress;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Distance <= 0)
            throw new ArgumentOutOfRangeException(nameof(Distance));
    }
}
