// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Akimbo.Components;

[RegisterComponent]
public sealed partial class AkimboComponent : Component
{
    /// <summary>
    /// Additional minimum spread angle added when akimbo mode is active.
    /// </summary>
    [DataField]
    public Angle MinAngle;

    /// <summary>
    /// Additional maximum spread angle added when akimbo mode is active.
    /// </summary>
    [DataField]
    public Angle MaxAngle;

    /// <summary>
    /// Multiplier applied to the weapon's spread angles while akimbo mode is active.
    /// </summary>
    [DataField]
    public float SpreadMultiplier = 1.75f;

    /// <summary>
    /// Multiplier applied to the weapon's firerate while akimbo mode is active.
    /// </summary>
    [DataField]
    public float FireRateMultiplier = 0.75f;

    /// <summary>
    /// Required skill level to use akimbo with this weapon.
    /// Set to <see langword="null"/> if no skill is required.
    /// </summary>
    [DataField]
    public int? RequiredLevel = 5;
}
