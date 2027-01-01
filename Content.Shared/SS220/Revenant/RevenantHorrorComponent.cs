// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;
using Content.Shared.FixedPoint;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Revenant;

/// <summary>
/// Configures the revenant's witness-based progression.
/// Witnesses are tracked by mind, not body, for the lifetime of this revenant.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RevenantHorrorComponent : Component
{
    [DataField]
    public float WitnessRadius = 5f;

    [DataField]
    public int MaxNewWitnesses = 4;

    [DataField]
    public FixedPoint2 WitnessReward = 5;

    [DataField]
    public FixedPoint2 WitnessRegenBonus = 0.5f;

    [DataField]
    public TimeSpan WitnessRegenDuration = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan ManifestReveal = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan ManifestStun = TimeSpan.FromSeconds(1);

    public readonly HashSet<EntityUid> RewardedWitnessMinds = [];
    public FixedPoint2 ActiveWitnessRegen;

    [AutoPausedField]
    public TimeSpan WitnessRegenUntil;
}

public sealed partial class RevenantManifestActionEvent : InstantActionEvent;
