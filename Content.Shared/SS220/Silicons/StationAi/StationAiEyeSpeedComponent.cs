// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Silicons.StationAi;

[RegisterComponent]
public sealed partial class StationAiEyeSpeedComponent : Component
{
    public const float MinSpeed = 1f;
    public const float MaxSpeed = 24f;
    public const float SpeedStep = 0.1f;
    public const int SpeedDecimals = 1;

    /// <summary>
    /// The selected normal flight speed, stored on the AI brain across eye replacements.
    /// Null uses the eye prototype's speed.
    /// </summary>
    [DataField]
    public float? Speed;
}
