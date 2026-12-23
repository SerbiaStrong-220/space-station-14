// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Fluids.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Mood.Components;

[RegisterComponent]
public sealed partial class MoodVisualMemoryComponent : Component
{
    [DataField]
    public float Range = 7f;

    [DataField]
    public float SmallBloodVolume = 5f;

    [DataField]
    public float LargeBloodVolume = 20f;

    [DataField]
    public float SmallPuddlePenalty = 4f;

    [DataField]
    public float LargePuddlePenalty = 6f;

    [DataField]
    public float SmallPuddleShock = 2f;

    [DataField]
    public float LargePuddleShock = 4f;

    [DataField]
    public float SmallCorpsePenalty = 2f;

    [DataField]
    public float AnimalCorpsePenalty = 4f;

    [DataField]
    public float HumanoidCorpsePenalty = 8f;

    [DataField]
    public ProtoId<ItemSizePrototype> SmallCorpseSize = "Small";

    [DataField]
    public float MaximumMoodPenalty = 12f;

    [DataField]
    public float MaximumShock = 10f;

    [DataField]
    public float ScreamThreshold = 6f;

    [DataField]
    public TimeSpan MemoryDuration = TimeSpan.FromMinutes(30);

    [DataField]
    public int MemoryLimit = 512;

    [DataField]
    public TimeSpan PartialHabituation = TimeSpan.FromMinutes(1);

    [DataField]
    public TimeSpan FullHabituation = TimeSpan.FromMinutes(3);

    [DataField]
    public float MinimumReaction = 0.25f;

    [DataField]
    public TimeSpan ScreamInterval = TimeSpan.FromMinutes(1);

    [ViewVariables]
    public TimeSpan Exposure;

    /// <summary>
    /// Observer-local elapsed time keeps remembered scenes and emote throttling frozen during map pauses.
    /// </summary>
    [ViewVariables]
    public TimeSpan Clock;

    [ViewVariables]
    public TimeSpan NextScream;

    [ViewVariables]
    public bool HasVisibleScene;

    /// <summary>
    /// Peak dirty-fluid volume in the continuously observed scene; spreading alone cannot cause another shock.
    /// </summary>
    [ViewVariables]
    public float BloodScenePeakVolume;

    /// <summary>
    /// Blood memory uses tiles, not puddle UIDs: merging or splitting a puddle must not create another scare.
    /// </summary>
    public Dictionary<(EntityUid Anchor, Vector2i Tile), (float Severity, TimeSpan Seen)> BloodMemory = new();

    public Dictionary<EntityUid, TimeSpan> CorpseMemory = new();

    public Dictionary<(EntityUid Anchor, Vector2i Tile), float> VisibleFluids = new();

    public HashSet<Entity<PuddleComponent>> Puddles = new();

    public HashSet<Entity<MobStateComponent>> Corpses = new();
}
