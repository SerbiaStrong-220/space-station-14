// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using System.Linq;

namespace Content.Shared.SS220.SupaKitchen;

[Prototype]
public sealed partial class CookingRecipePrototype : IPrototype
{
    [ViewVariables]
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField("name")]
    private string _name = string.Empty;

    [DataField("reagents")]
    private Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> _ingsReagents = new();

    [DataField("solids")]
    private Dictionary<ProtoId<EntityPrototype>, uint> _ingsSolids = new();

    [DataField]
    public ProtoId<EntityPrototype> Result { get; private set; } = string.Empty;

    [DataField(required: true)]
    public ProtoId<CookingInstrumentTypePrototype> InstrumentType { get; private set; }

    [DataField("time")]
    public uint CookTime { get; private set; } = 5;

    public string Name => _name;

    public IReadOnlyDictionary<string, FixedPoint2> IngredientsReagents => _ingsReagents.ToDictionary(d => d.Key.Id, d => d.Value);
    public IReadOnlyDictionary<string, uint> IngredientsSolids => _ingsSolids.ToDictionary(d => d.Key.Id, d => d.Value);

    [DataField]
    public List<string> RecipeTags = new();

    /// <summary>
    /// Is this recipe unavailable in normal circumstances?
    /// </summary>
    [DataField]
    public bool SecretRecipe = false;

    [DataField]
    public Color? Color;

    /// <summary>
    ///    Count the number of ingredients in a recipe for sorting the recipe list.
    ///    This makes sure that where ingredient lists overlap, the more complex
    ///    recipe is picked first.
    /// </summary>
    public FixedPoint2 IngredientCount()
    {
        FixedPoint2 n = 0;
        n += _ingsReagents.Count; // number of distinct reagents
        foreach (FixedPoint2 i in _ingsSolids.Values) // sum the number of solid ingredients
        {
            n += i;
        }
        return n;
    }
}
