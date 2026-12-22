// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Atmos.Rotting;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Fluids.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.SS220.Mood.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class MoodComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Score;

    [DataField, AutoNetworkedField]
    public float Sanity = 100f;

    [DataField, AutoNetworkedField]
    public MoodLevel Mood = MoodLevel.Indifferent;

    [DataField, AutoNetworkedField]
    public SanityLevel MentalState = SanityLevel.Neutral;

    [DataField]
    public HashSet<ProtoId<DamageTypePrototype>> InjuryDamageTypes = new()
    {
        "Blunt", "Slash", "Piercing", "Heat", "Shock", "Cold", "Caustic",
    };

    [DataField]
    public float PositiveMultiplier = 1f;

    [DataField]
    public float NegativeMultiplier = 1f;

    [DataField]
    public float MinimumSanity;

    [DataField]
    public float MaximumSanity = 150f;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRefusal;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextInspection;

    [DataField]
    public TimeSpan RefusalCooldown = TimeSpan.FromSeconds(10);

    [DataField]
    public float RefusalChance = 0.03f;

    [DataField]
    public float MaterialSavingChance = 0.01f;

    /// <summary>
    /// Fraction of the paid cost to refund on success; 0.05 means 5%. Capped at 0.05 when queued.
    /// </summary>
    [DataField]
    public float MaterialSavingFraction = 0.05f;

    [DataField]
    public Dictionary<SanityLevel, float> MovementMultipliers = new()
    {
        [SanityLevel.Insane] = 0.85f,
        [SanityLevel.Crazy] = 0.9f,
        [SanityLevel.Unstable] = 0.95f,
        [SanityLevel.Disturbed] = 1f,
        [SanityLevel.Neutral] = 1.025f,
        [SanityLevel.Great] = 1.05f,
    };

    /// <summary>
    /// Multiplies duration, not action speed: values below one make newly started DoAfters faster.
    /// </summary>
    [DataField]
    public Dictionary<SanityLevel, float> DoAfterMultipliers = new()
    {
        [SanityLevel.Insane] = 1.25f,
        [SanityLevel.Crazy] = 1.2f,
        [SanityLevel.Unstable] = 1.1f,
        [SanityLevel.Disturbed] = 1f,
        [SanityLevel.Neutral] = 0.95f,
        [SanityLevel.Great] = 0.9f,
    };

    [DataField]
    public Dictionary<SanityLevel, float> HungerMultipliers = new()
    {
        [SanityLevel.Insane] = 1.2f,
        [SanityLevel.Crazy] = 1.15f,
        [SanityLevel.Unstable] = 1.1f,
        [SanityLevel.Disturbed] = 1f,
        [SanityLevel.Neutral] = 0.95f,
        [SanityLevel.Great] = 0.9f,
    };

    /// <summary>
    /// One active status-effect entity per category; replacing a cause must not stack its variants.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, EntityUid> Moodlets = new();

    [DataField, AutoNetworkedField]
    public bool Active = true;

    [ViewVariables]
    public bool EnvironmentDirty = true;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEnvironmentUpdate;

    [ViewVariables]
    public HashSet<Entity<PuddleComponent>> NearbyPuddles = new();

    [ViewVariables]
    public HashSet<Entity<RottingComponent>> NearbyRotting = new();
}
