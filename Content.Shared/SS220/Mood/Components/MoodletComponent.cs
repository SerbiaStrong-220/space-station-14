// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Mood.Components;

[RegisterComponent]
public sealed partial class MoodletComponent : Component
{
    /// <summary>
    /// Mutually exclusive cause shared by variants such as fed, hungry and starving.
    /// </summary>
    [DataField(required: true)]
    public string Category = string.Empty;

    [DataField(required: true)]
    public float Change;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// Null keeps the effect until its source explicitly removes it; reapplication refreshes finite durations.
    /// </summary>
    [DataField]
    public TimeSpan? Duration;
}
