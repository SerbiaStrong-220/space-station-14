// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using System.Numerics;
using Content.Shared.EntityEffects;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Defines a server-authoritative action cast timeline with one execution keyframe.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ActionTimelineComponent : Component
{
    /// <summary>
    /// Total cast and recovery time.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan Duration;

    /// <summary>
    /// Movement speed multiplier while the timeline is active.
    /// </summary>
    [DataField]
    public float MovementMultiplier = 1f;

    /// <summary>
    /// Keeps the performer facing the current target.
    /// </summary>
    [DataField]
    public bool LockFacing;

    //SS220-dragon-breath begin
    /// <summary>
    /// Allows a directional channeled action to override the original facing target after execution.
    /// Such timelines cannot have target effects, because their initial target need not remain valid.
    /// </summary>
    [DataField]
    public bool AllowFacingDirectionOverride;
    //SS220-dragon-breath end

    /// <summary>
    /// Optional visual attached to the target until execution or cancellation.
    /// </summary>
    [DataField]
    public EntProtoId? CastRune;

    /// <summary>
    /// Chronologically ordered keyframes.
    /// </summary>
    [DataField(required: true)]
    public List<ActionTimelineFrame> Frames = new();
}

/// <summary>
/// Effects and presentation triggered at a time relative to the beginning of a timeline.
/// </summary>
[DataDefinition]
public sealed partial class ActionTimelineFrame
{
    [DataField]
    public TimeSpan At;

    /// <summary>
    /// Exactly one keyframe executes and revalidates the action itself.
    /// </summary>
    [DataField]
    public bool PerformAction;

    [DataField]
    public SoundSpecifier? Sound;

    [DataField]
    public EntProtoId? Visual;

    [DataField]
    public LocId? Speech;

    [DataField]
    public Vector2 SpriteOffset;

    [DataField]
    public TimeSpan SpriteMotionDuration;

    /// <summary>
    /// Effects applied only at or after successful action execution.
    /// </summary>
    [DataField]
    public List<EntityEffect> CasterEffects = new();

    /// <summary>
    /// Effects applied to an entity target at or after successful action execution.
    /// Target range, access and eligibility are revalidated before each effect.
    /// </summary>
    [DataField]
    public List<EntityEffect> TargetEffects = new();
}
