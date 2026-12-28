// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.SS220.Hallucination;

namespace Content.Server.SS220.Hallucination;

[RegisterComponent]
public sealed partial class HallucinationSourceComponent : Component
{
    /// <summary>
    /// Simple flag to make effect switchable
    /// </summary>
    [DataField]
    public bool IsActive = true;

    /// <summary>
    /// So i kinda need to write !HallucinationSetting params
    /// </summary>
    [DataField]
    public HallucinationSetting Hallucination;

    /// <summary>
    /// In that range hallucination will be applied to entities
    /// </summary>
    [DataField("range")]
    public float RangeOfHallucinations = 1f;

    /// <summary>
    /// Whether a source requires an unobstructed path to each target.
    /// </summary>
    [DataField]
    public bool RequireLineOfSight;

    /// <summary>
    /// Raise the cancellable source attempt event before a pulse.
    /// </summary>
    [DataField]
    public bool RaiseAttemptEvent;

    /// <summary>
    /// Next time after which we will check entities to send them hallucination
    /// </summary>
    [ViewVariables]
    public TimeSpan NextUpdateTime = default!;
}

/// <summary>
/// Raised before an active hallucination source attempts to affect nearby entities.
/// </summary>
[ByRefEvent]
public record struct HallucinationSourceAttemptEvent(bool Cancelled = false);
