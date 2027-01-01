// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.FixedPoint;
using Content.Shared.SS220.Hallucination;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Revenant;

/// <summary>
/// Configures the revenant's non-lethal progression and paranormal abilities.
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

    [DataField]
    public FixedPoint2 PoltergeistCost = 35;

    [DataField]
    public float PoltergeistRadius = 5f;

    [DataField]
    public int PoltergeistMaxItems = 4;

    [DataField]
    public TimeSpan PoltergeistDuration = TimeSpan.FromSeconds(12);

    [DataField]
    public int PoltergeistThrows = 3;

    [DataField]
    public Vector2 PoltergeistDebuffs = new(2, 6);

    [DataField]
    public FixedPoint2 VortexCost = 25;

    [DataField]
    public FixedPoint2 ScatterCost = 40;

    [DataField]
    public float VortexRange = 4f;

    [DataField]
    public float VortexRadius = 4f;

    [DataField]
    public int VortexMaxItems = 12;

    [DataField]
    public Vector2 VortexDebuffs = new(1, 5);

    [DataField]
    public Vector2 ScatterDebuffs = new(2, 5);

    [DataField]
    public TimeSpan BlightDuration = TimeSpan.FromSeconds(8);

    [DataField]
    public float BlightSpeed = 0.75f;

    [DataField]
    public float BlightStamina = 15f;

    [DataField]
    public FixedPoint2 NightmareCost = 35;

    [DataField]
    public float NightmareRange = 5f;

    [DataField]
    public float NightmareRadius = 3f;

    [DataField]
    public int NightmareMaxTargets = 4;

    [DataField]
    public SoundSpecifier NightmareSound = new SoundPathSpecifier("/Audio/Effects/demon_attack1.ogg",
        AudioParams.Default.WithVolume(-8f));

    [DataField]
    public HallucinationSetting Nightmare = new(2f, 3f, 5f, 20f,
        "HallucinationRevenantNightmare", "MindShield", null, false);
}

public sealed partial class RevenantManifestActionEvent : InstantActionEvent;
public sealed partial class RevenantPoltergeistActionEvent : InstantActionEvent;
public sealed partial class RevenantVortexActionEvent : WorldTargetActionEvent;
public sealed partial class RevenantScatterActionEvent : InstantActionEvent;
public sealed partial class RevenantNightmareActionEvent : WorldTargetActionEvent;
