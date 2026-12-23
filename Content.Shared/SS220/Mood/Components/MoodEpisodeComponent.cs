// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.SS220.Mood.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MoodEpisodeComponent : Component
{
    [DataField]
    public MoodEpisodeStage Stage;

    [DataField]
    public float RiskSanity = 50f;

    [DataField]
    public float MaximumChance = 0.15f;

    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    [DataField]
    public float RecoverySanity = 60f;

    [DataField]
    public TimeSpan RecoveryDuration = TimeSpan.FromSeconds(30);

    [DataField]
    public float DeepeningSanity = 25f;

    [DataField]
    public TimeSpan DeepeningDelay = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan DeepeningRamp = TimeSpan.FromMinutes(5);

    [DataField]
    public float InitialDeepeningChance = 0.02f;

    [DataField]
    public float MaximumDeepeningChance = 0.1f;

    [DataField]
    public TimeSpan RequiredTreatment = TimeSpan.FromSeconds(60);

    [DataField]
    public float TreatmentSanityPerSecond = 1f;

    [DataField]
    public float TreatmentSanityCap = 100f;

    [ViewVariables]
    public TimeSpan LowSanityDuration;

    [ViewVariables]
    public TimeSpan RecoveryProgress;

    /// <summary>
    /// Effective treatment time in this episode; never credited in advance or carried into another episode.
    /// </summary>
    [ViewVariables]
    public TimeSpan TreatmentProgress;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWorkPopup;
}

public enum MoodEpisodeStage : byte
{
    None,
    Depressive,
    Deep,
}
