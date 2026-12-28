// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Body.Components;
using Content.Shared.DoAfter;
using Content.Shared.Nutrition.Components;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.UI;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Vampire.Components;

/// <summary>
/// Server-only state of a neophyte. Only the owner receives the book snapshot.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VampireComponent : Component
{
    [DataField]
    public EntityUid? BoundMind;

    [DataField]
    public EntityUid? Rule;

    [ViewVariables]
    public bool Revoked;

    /// <summary>
    /// Last snapshot sent to the owner during the current book session.
    /// </summary>
    public VampireBookState? LastBookState;

    [DataField]
    public float Blood = 300;

    [DataField]
    public Dictionary<VampireAbility, EntityUid> Actions = [];

    [ViewVariables]
    public EntityUid? Prey;

    [ViewVariables]
    public DoAfterId? FeedDoAfter;

    [ViewVariables]
    public DoAfterId? PreyDoAfter;

    [ViewVariables]
    public EntityUid? FeedingAudio;

    [ViewVariables, AutoPausedField]
    public TimeSpan NextHeartbeat;

    [ViewVariables]
    public bool SipCompleted;

    [ViewVariables, AutoPausedField]
    public TimeSpan NextSip;

    /// <summary>
    /// A consciously restarted low-blood feeding attempt permits one more sip only.
    /// </summary>
    [ViewVariables]
    public bool DangerousSip;

    [ViewVariables]
    public EntityUid? WarnedPrey;

    [ViewVariables]
    public int AlertLevel = -1;

    [ViewVariables]
    public bool InHunger;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRegen;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CoughUntil;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCough;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextVomit;

    // Runtime snapshots of the original biological components; they are restored when the curse is lifted.
    [ViewVariables]
    public HungerComponent? OriginalHunger;

    [ViewVariables]
    public float HungerBeforeCurse;

    [ViewVariables]
    public ThirstComponent? OriginalThirst;

    [ViewVariables]
    public RespiratorComponent? OriginalRespirator;
}
