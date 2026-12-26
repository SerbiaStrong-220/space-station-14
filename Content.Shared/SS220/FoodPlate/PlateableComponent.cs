// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.FoodPlate;

/// <summary>
/// Allows food to be served on a plate. Inherited from FoodBase.
/// Disable for non-food items, packaging, and meals that already include tableware.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PlateableComponent : Component
{
    [DataField]
    public bool Enabled = true;
}
