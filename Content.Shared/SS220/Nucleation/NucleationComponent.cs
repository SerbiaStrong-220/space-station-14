// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Nucleation;

[RegisterComponent]
public sealed partial class NucleationComponent : Component
{
    [DataField]
    public float NutritionPerRad;

    [DataField(required: true)]
    public float FullNutrition;

    [DataField]
    public float MaxExplosionRadius;

    [DataField]
    public float MaxFlashRadius;

    [DataField]
    public TimeSpan FlashDuration;

    public bool GibTriggered;
}
