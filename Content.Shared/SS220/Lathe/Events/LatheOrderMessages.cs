// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Lathe.Events;

[Serializable, NetSerializable]
public sealed class LatheOrderRequestMessage(string recipe, int quantity) : BoundUserInterfaceMessage
{
    public readonly string Recipe = recipe;
    public readonly int Quantity = quantity;
}

[Serializable, NetSerializable]
public sealed class LatheOrderOfferMessage(Guid token, ProtoId<LatheRecipePrototype> recipe, int quantity,
    Dictionary<ProtoId<MaterialPrototype>, int> materials) : BoundUserInterfaceMessage
{
    public readonly Guid Token = token;
    public readonly ProtoId<LatheRecipePrototype> Recipe = recipe;
    public readonly int Quantity = quantity;
    public readonly Dictionary<ProtoId<MaterialPrototype>, int> Materials = materials;
}

[Serializable, NetSerializable]
public sealed class LatheOrderConfirmMessage(Guid token) : BoundUserInterfaceMessage
{
    public readonly Guid Token = token;
}
