// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.LiquidSplatters;

/// <summary>
///     Global tuning values for liquid splatters: how much liquid lands on weapons and clothing,
///     which reagents clean it off, and how fast absorbents soak it up.
/// </summary>
[Prototype]
public sealed partial class LiquidSplattersSettingsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Units of liquid added to each clothing item per point of physical melee damage.
    /// </summary>
    [DataField]
    public FixedPoint2 ClothingSolutionScale = 0.15f;

    /// <summary>
    ///     Units of liquid added to the weapon per point of physical melee damage.
    /// </summary>
    [DataField]
    public FixedPoint2 DamageSolutionScale = 0.3f;

    /// <summary>
    ///     Inventory slot name → probability (0-1) that the attacker's item in that slot gets splattered on a hit.
    /// </summary>
    [DataField]
    public Dictionary<string, float> ClothingSlotChances = new();

    /// <summary>
    ///     Reagents that wash splatters off, and how many splatter units one unit of the reagent removes.
    ///     Only what was used is spent: removing X units of splatters takes X / effectiveness of the reagent.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> CleaningReagentsEffectiveness = new();

    /// <summary>
    ///     Cleaning reagents that only rinse: what they wash off is kept with its DNA. Stepping into a puddle
    ///     returns it to that puddle, any other washing spills it on the floor under the washed entity.
    ///     Other cleaning reagents destroy what they wash off.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> RinsingReagents = new();

    /// <summary>
    ///     Minimum physical melee damage required for a hit to cause splatters.
    /// </summary>
    [DataField]
    public FixedPoint2 MinSplatterDamage = 1.0f;

    /// <summary>
    ///     Do-after duration in seconds per unit of liquid soaked up with an absorbent (rag, mop).
    /// </summary>
    [DataField]
    public float AbsorbentSecondsPerUnit = 0.4f;

    /// <summary>
    ///     Blood left on a needle (implanter, syringe, hypospray, medipen) by each use on someone.
    /// </summary>
    [DataField]
    public FixedPoint2 NeedleBloodAmount = 0.5f;

    /// <summary>
    ///     Share of a puddle's volume taken by one step into it.
    /// </summary>
    [DataField]
    public float PuddleStepFraction = 0.02f;

    /// <summary>
    ///     Upper limit of liquid taken from a puddle by one step, in units.
    /// </summary>
    [DataField]
    public FixedPoint2 PuddleStepMaxAmount = 0.5f;

    /// <summary>
    ///     Lower limit of liquid taken from a puddle by one step, in units.
    ///     Without it the fraction of a small puddle rounds down to nothing and the puddle can never be walked dry.
    /// </summary>
    [DataField]
    public FixedPoint2 PuddleStepMinAmount = 0.1f;

    /// <summary>
    ///     Multiplier of the taken amount when the mob is lying (crawling or dragged).
    /// </summary>
    [DataField]
    public float PuddleCrawlMultiplier = 3f;

    /// <summary>
    ///     Slots touching the floor when walking through a puddle; their worn items share the taken liquid.
    ///     With none of them worn, the liquid touches the body.
    /// </summary>
    [DataField]
    public List<string> PuddleWalkSlots = new();

    /// <summary>
    ///     Slots touching the floor when lying in a puddle; their worn items share the taken liquid.
    /// </summary>
    [DataField]
    public List<string> PuddleCrawlSlots = new();
}
