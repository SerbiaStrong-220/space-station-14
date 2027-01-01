// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Mood.Events;

[ByRefEvent]
public record struct MoodletAddAttemptEvent(EntProtoId Prototype, bool Cancelled = false);

/// <summary>
/// Raised after a state refresh even when neither mood nor sanity crosses a threshold.
/// </summary>
[ByRefEvent]
public readonly record struct MoodStateChangedEvent;

/// <summary>
/// Change is a delta in sanity points, not points per second; subscribers may modify or cancel it.
/// </summary>
[ByRefEvent]
public record struct SanityChangeAttemptEvent(float Change, bool Cancelled = false);

[ByRefEvent]
public readonly record struct HungerThresholdChangedEvent(HungerThreshold Threshold);

[ByRefEvent]
public record struct HungerGetDecayMultiplierEvent(float Multiplier = 1f);

public sealed partial class MoodAlertEvent : BaseAlertEvent;

[ByRefEvent]
public record struct MoodWorkAttemptEvent(DoAfterArgs Args, bool Cancelled = false);

[ByRefEvent]
public readonly record struct MoodEnvironmentChangedEvent(EntityUid Source);
