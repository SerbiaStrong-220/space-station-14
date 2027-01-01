// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Body.Components;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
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

    /// <summary>
    /// A synchronous server-authorized Book action is opening or closing the UI.
    /// </summary>
    public bool OpeningBook;

    [DataField]
    public float Blood = 300;

    /// <summary>
    /// Experience towards the next Knowledge point. Only the server can award experience.
    /// </summary>
    [ViewVariables]
    public int Experience;

    [ViewVariables]
    public int Knowledge;

    /// <summary>
    /// Actual player blood drawn that has not yet reached another 50-unit experience threshold.
    /// </summary>
    [ViewVariables]
    public FixedPoint2 ExperienceBloodRemainder;

    /// <summary>
    /// Data-only identity samples, keyed by their source body. Never networked.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, VampireDnaSample> StoredDna = [];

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
    /// The victim's mind at the beginning of the current feed, if it had one.
    /// </summary>
    [ViewVariables]
    public EntityUid? PreyMind;

    /// <summary>
    /// Useful blood received from the same player during this uninterrupted feed.
    /// </summary>
    [ViewVariables]
    public FixedPoint2 ContinuousFeedBlood;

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
