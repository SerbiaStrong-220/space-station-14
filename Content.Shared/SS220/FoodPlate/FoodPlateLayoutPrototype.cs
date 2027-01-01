// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.FoodPlate;

[Prototype]
public sealed partial class FoodPlateLayoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Alternative arrangements. Each row gives its width and vertical offset in pixels.</summary>
    [DataField(required: true)]
    public List<List<Vector2>> Rows = new();

    [DataField(required: true)]
    public float MaxHeight;
}
