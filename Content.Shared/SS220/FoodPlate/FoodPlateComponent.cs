// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Item;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.FoodPlate;

[RegisterComponent, NetworkedComponent]
public sealed partial class FoodPlateComponent : Component
{
    public const string ContainerId = "food_plate";

    [DataField(required: true)]
    public ProtoId<FoodPlateLayoutPrototype> Layout;

    [DataField(required: true)]
    public int MaxItems;

    [DataField(required: true)]
    public int MaxWeight;

    [DataField]
    public ProtoId<ItemSizePrototype>? MaxItemSize;

    [DataField]
    public ProtoId<ItemSizePrototype> FullSize = "Normal";

    [DataField]
    public EntityWhitelist? Blacklist;

    public Container Contents = default!;
}
