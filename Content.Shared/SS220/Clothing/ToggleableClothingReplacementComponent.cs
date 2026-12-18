// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Clothing.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Clothing;

/// <summary>
/// Holds the displaced garment while the attached clothing is equipped.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ToggleableClothingSystem))]
public sealed partial class ToggleableClothingReplacementComponent : Component
{
    [ViewVariables]
    public ContainerSlot Storage = default!;
}
