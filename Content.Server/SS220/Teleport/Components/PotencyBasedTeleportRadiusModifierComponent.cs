// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Server.SS220.Teleport.Components;

/// <summary>
/// Scales the teleport radius with produce potency. Potency at or below MinPotency leaves the radius unchanged.
/// </summary>
[RegisterComponent]
public sealed partial class PotencyBasedTeleportRadiusModifierComponent : Component, ISerializationHooks
{
    /// <summary>Potency above which the multiplier starts changing.</summary>
    [DataField(required: true)]
    public float MinPotency;

    /// <summary>Potency at which the radius stops increasing.</summary>
    [DataField(required: true)]
    public float MaxPotency;

    /// <summary>Radius multiplier at or above MaxPotency.</summary>
    [DataField(required: true)]
    public float MaxMultiplier;

    void ISerializationHooks.AfterDeserialization()
    {
        if (!float.IsFinite(MinPotency) || MinPotency < 0)
            throw new ArgumentOutOfRangeException(nameof(MinPotency));

        if (!float.IsFinite(MaxPotency) || MaxPotency <= MinPotency)
            throw new ArgumentOutOfRangeException(nameof(MaxPotency), MaxPotency, "Must exceed minPotency.");

        if (!float.IsFinite(MaxMultiplier) || MaxMultiplier <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxMultiplier));
    }
}
