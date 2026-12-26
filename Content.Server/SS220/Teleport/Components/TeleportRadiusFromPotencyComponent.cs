// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Server.SS220.Teleport.Components;

/// <summary>
/// Interpolates between the base and maximum teleport radii using the harvested seed's potency.
/// </summary>
[RegisterComponent]
public sealed partial class TeleportRadiusFromPotencyComponent : Component, ISerializationHooks
{
    /// <summary>Potency at which the provider's base radius applies.</summary>
    [DataField(required: true)]
    public float MinPotency;

    /// <summary>Potency at which the radius stops increasing.</summary>
    [DataField(required: true)]
    public float MaxPotency;

    /// <summary>Maximum travel radius in metres at or above MaxPotency.</summary>
    [DataField(required: true)]
    public float MaxRadius;

    void ISerializationHooks.AfterDeserialization()
    {
        if (!float.IsFinite(MinPotency))
            throw new ArgumentOutOfRangeException(nameof(MinPotency));

        if (!float.IsFinite(MaxPotency) || MaxPotency <= MinPotency)
            throw new ArgumentOutOfRangeException(nameof(MaxPotency), MaxPotency, "Must exceed minPotency.");

        if (!float.IsFinite(MaxRadius) || MaxRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxRadius));
    }
}
