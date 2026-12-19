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
    ///     Reagents that clean splatters on touch, and how many splatter units one unit of the reagent removes.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> CleaningReagentsEffectiveness = new();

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
}
