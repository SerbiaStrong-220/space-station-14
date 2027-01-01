// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.DarkReaper;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SharedDarkReaperSystem), Friend = AccessPermissions.ReadWriteExecute, Other = AccessPermissions.Read)]
public sealed partial class DarkReaperComponent : Component
{
    public const string ConsumedContainerId = "consumed";

    [ViewVariables, DataField]
    public EntProtoId PortalEffectPrototype = "DarkReaperPortalEffect";

    /// <summary>
    /// Wheter the Dark Reaper is currently in physical form or not.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public bool PhysicalForm = false;

    /// <summary>
    /// Max progression stage
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), DataField, AutoNetworkedField]
    public int MaxStage = 3; // if you change max stage, you MUST change damage for every stage below

    /// <summary>
    /// Stage at which station receives alert
    /// </summary>
    [DataField(serverOnly: true)]
    public int AlertStage = 3;

    [DataField(serverOnly: true)]
    public string AlertLevelOnAlertStage = "delta";

    /// <summary>
    /// Progression stage
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public int CurrentStage = 1;

    [ViewVariables(VVAccess.ReadWrite), AutoNetworkedField]
    public int Consumed = 0;

    /// DEATH ///

    /// <summary>
    /// Sound played when reaper dies
    /// </summary>
    [ViewVariables, DataField]
    public SoundSpecifier SoundDeath = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_dead.ogg", new()
    {
        MaxDistance = 9
    });

    [ViewVariables, DataField]
    public SoundSpecifier HitSound = new SoundCollectionSpecifier("DarkReaperHit");

    [ViewVariables, DataField]
    public SoundSpecifier SwingSound = new SoundCollectionSpecifier("DarkReaperSwing");

    [ViewVariables, DataField(serverOnly: true)]
    public HashSet<EntProtoId> SpawnOnDeathPool = new()
    {
        "OrganHumanLegLeft",
        "OrganHumanLegRight",
        "OrganHumanFootLeft",
        "OrganHumanFootRight",
        "OrganHumanArmLeft",
        "OrganHumanArmRight",
        "OrganHumanHandLeft",
        "OrganHumanHandRight",
        "OrganSkeletonPersonTorso",
        "NormalHeadSkeleton",
    };

    [DataField]
    public int SpawnOnDeathAmount = 8;

    [DataField]
    public int SpawnOnDeathAdditionalPerStage = 4;

    [DataField]
    public float SpawnOnDeathImpulseStrength = 30;

    /// ABILITY STATS ///

    /// STUN

    /// <summary>
    /// For how long reaper emites a bright red glow
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public TimeSpan StunGlareLength = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Stun ability radius, in tiles
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public float StunAbilityRadius = 3;

    /// <summary>
    /// Radius in which stun ability breaks lights
    /// </summary>
    [ViewVariables, DataField]
    public float StunAbilityLightBreakRadius = 4.5f;

    /// <summary>
    /// StunAbilityConfusion - radius in which entities are affected by confusion
    /// </summary>
    [DataField]
    public float StunAbilityConfusion = 12f;
    /// <summary>
    /// ConfusionDuration - duration of the confusion effect
    /// </summary>
    [DataField]
    public TimeSpan ConfusionDuration = TimeSpan.FromSeconds(7);
    /// <summary>
    /// ConfusionEffectName - name of effect that applied
    /// </summary>
    [DataField]
    public EntProtoId ConfusionEffectName = "FlashSlowdownStatusEffect";

    /// <summary>
    /// Duration of the stun that is applied by the ability
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public TimeSpan StunDuration = TimeSpan.FromSeconds(4);

    [ViewVariables, DataField, AutoNetworkedField]
    public string LightBehaviorFlicker = "flicker";

    /// <summary>
    /// Stun ability sound
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier StunAbilitySound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_scrm.ogg");

    /// ROFL

    /// <summary>
    /// Rofl sound
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier RolfAbilitySound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_rolf.ogg", new()
    {
        MaxDistance = 7
    });

    /// MATERIALIZE

    /// <summary>
    /// How long reaper can stay materialized, depending on stage
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public List<TimeSpan> MaterializeDurations = new()
    {
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(40)
    };

    public TimeSpan CooldownAfterMaterialize = TimeSpan.FromSeconds(3);

    [ViewVariables, DataField, AutoNetworkedField]
    public float MaterialMovementSpeed = 4f;

    [ViewVariables, DataField, AutoNetworkedField]
    public float UnMaterialMovementSpeed = 7f;

    /// <summary>
    /// Sound played before portal opens
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier PortalOpenSound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_gate_open.ogg", new()
    {
        MaxDistance = 8,
    });

    /// <summary>
    /// Sound played before portal closes
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier PortalCloseSound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_gate_close.ogg", new()
    {
        MaxDistance = 7,
    });

    /// CONSOOM

    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier ConsumeAbilitySound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_eat.ogg", new()
    {
        MaxDistance = 8,
    });

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public DamageSpecifier HealPerConsume = new();

    /// <summary>
    /// Entity that spawns when dark reaper consumes people.
    /// Intended to be a replacement for giblets, as dark reaper no longer gibs people.
    /// </summary>
    [DataField]
    public EntProtoId EntityToSpawnAfterConsuming = "SS220Gore";

    /// <summary>
    /// Remains spawned instead of organic gore after consuming an IPC.
    /// </summary>
    [DataField(serverOnly: true)]
    public EntProtoId IpcEntityToSpawnAfterConsuming = "SS220IpcScrap";

    /// <summary>
    /// Probability than item in inventory slot gets dropped when target is consumed.
    /// Rolls for each inventory slot.
    /// </summary>
    [DataField(serverOnly: true)]
    public float InventoryDropProbabilityOnConsumed = 0.5f;

    /// STAGE PROGRESSION

    [ViewVariables, DataField, AutoNetworkedField]
    public SoundSpecifier LevelupSound = new SoundPathSpecifier("/Audio/SS220/DarkReaper/jnec_levelup.ogg", new()
    {
        MaxDistance = 8,
    });

    /// <summary>
    /// DamageSpecifier for melee damage that Dark Reaper does at every stage.
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public List<Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2>> StageMeleeDamage = new()
    {
        // Stage 1
        new()
        {
            { "Slash", 12 },
            { "Piercing", 4 },
            { "Structural", 20 },
        },

        // Stage 2
        new()
        {
            { "Slash", 16 },
            { "Piercing", 8 },
            { "Structural", 40 },
        },

        // Stage 3
        new()
        {
            { "Slash", 20 },
            { "Piercing", 16 },
            { "Structural", 60 },
        }
    };

    /// <summary>
    /// DamageSpecifier for melee damage that Dark Reaper does at every stage.
    /// </summary>
    [ViewVariables, DataField, AutoNetworkedField]
    public List<DamageModifierSet> StageDamageResists = new()
    {
        // Stage 1
        new()
        {
            Coefficients = new()
            {
                {"Radiation", 0},
                {"Piercing", 0.7f},
                {"Heat", 0.7f},
            }
        },

        // Stage 2
        new()
        {
            Coefficients = new()
            {
                {"Radiation", 0},
                {"Piercing", 0.6f},
                {"Heat", 0.6f},
            }
        },

        // Stage 3
        new()
        {
            Coefficients = new()
            {
                {"Piercing", 0.5f},
                {"Slash", 0.5f},
                {"Blunt", 0.5f},
                {"Heat", 0.5f},
                {"Cold", 0.25f},
                {"Shock", 0.25f},
                {"Cellular", 0},
                {"Radiation", 0},
            }
        }
    };

    public List<int> ConsumedPerStage = new()
    {
        // stage 1 is free (initial)
        3,
        8,
    };

    /// ABILITIES ///
    [DataField]
    public EntProtoId RoflAction = "ActionDarkReaperRofl";
    [DataField]
    public EntProtoId StunAction = "ActionDarkReaperStun";
    [DataField]
    public EntProtoId ConsumeAction = "ActionDarkReaperConsume";
    [DataField]
    public EntProtoId MaterializeAction = "ActionDarkReaperMaterialize";
    [DataField]
    public EntProtoId BloodMistAction = "ActionDarkReaperBloodMist";

    [DataField, AutoNetworkedField]
    public EntityUid? RoflActionEntity;
    [DataField, AutoNetworkedField]
    public EntityUid? StunActionEntity;
    [DataField, AutoNetworkedField]
    public EntityUid? ConsumeActionEntity;
    [DataField, AutoNetworkedField]
    public EntityUid? MaterializeActionEntity;
    [DataField, AutoNetworkedField]
    public EntityUid? BloodMistActionEntity;

    // ABILITY STATES ///
    [ViewVariables, AutoNetworkedField]
    public TimeSpan? StunScreamStart;

    [ViewVariables]
    public EntityUid? ActivePortal;

    [ViewVariables, NonSerialized]
    public EntityUid? PlayingPortalAudio;

    [ViewVariables, NonSerialized]
    public EntityUid? ConsoomAudio;

    [ViewVariables]
    public TimeSpan? MaterializedStart;

    [ViewVariables, AutoNetworkedField]
    public TimeSpan? BloodMistStart;

    [DataField]
    public TimeSpan? SpawnedTime;

    // YOU ALWAYS MUST SYNC THIS WITH STAGES
    [DataField]
    public List<DamageSpecifier> NonActiveDamagePerInterval = new()
    {
        new DamageSpecifier
        {
            DamageDict = { ["Blunt"] = FixedPoint2.New(0.4f) },
        },
        new DamageSpecifier
        {
            DamageDict = { ["Blunt"] = FixedPoint2.New(0.5f) },
        },
        new DamageSpecifier
        {
            DamageDict = { ["Blunt"] = FixedPoint2.New(0.7f) },
        },
    };

    [DataField, AutoPausedField]
    public TimeSpan NextDamageTime;

    [DataField]
    public TimeSpan DamageInterval = TimeSpan.FromSeconds(1f);

    [DataField, AutoNetworkedField]
    public Dictionary<int, float> LifestealPerStage = new()
    {
        { 1, 5f },
        { 2, 10f },
        { 3, 20f },
    };
}

[Serializable, NetSerializable]
public enum DarkReaperVisual
{
    Stage,
    PhysicalForm,
    StunEffect,
    GhostCooldown,
}
