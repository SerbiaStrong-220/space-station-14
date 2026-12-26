// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.Lathe;

public sealed partial class LatheRecipeBatch
{
    [NonSerialized]
    public EntityUid? Initiator;

    /// <summary>
    /// Paid cost per item, captured after machine discounts for refunds and material savings.
    /// </summary>
    [NonSerialized]
    public Dictionary<ProtoId<MaterialPrototype>, int>? ReservedMaterials;
}
