// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Nucleation;

/// <summary>
/// Converts radiation into nutrition and defines the final burst when a nucleate is gibbed.
/// </summary>
[RegisterComponent]
public sealed partial class NucleationComponent : Component
{
    /// <summary>Nutrition gained per absorbed rad.</summary>
    [DataField]
    public float NutritionPerRad;

    /// <summary>Nutrition at which the burst reaches its configured maximum radius.</summary>
    [DataField(required: true)]
    public float FullNutrition;

    /// <summary>Maximum burst radius in game tiles.</summary>
    [DataField]
    public float MaxExplosionRadius;

    /// <summary>Maximum flash radius in game tiles.</summary>
    [DataField]
    public float MaxFlashRadius;

    /// <summary>Duration of the flash applied to affected entities.</summary>
    [DataField]
    public TimeSpan FlashDuration;

    /// <summary>Prevents triggering the final burst twice.</summary>
    public bool GibTriggered;
}
