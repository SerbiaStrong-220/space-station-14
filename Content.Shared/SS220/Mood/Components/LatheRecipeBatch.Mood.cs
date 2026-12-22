// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.Lathe;

public sealed partial class LatheRecipeBatch
{
    // Store the reservation on the order, not on the operator: another player may use the same machine.

    [NonSerialized]
    public EntityUid? MoodInitiator;

    [NonSerialized]
    public float MoodSavingChance;

    [NonSerialized]
    public float MoodSavingFraction;

    /// <summary>
    /// Paid cost per item, not per batch, captured after machine discounts for refunds and savings.
    /// </summary>
    [NonSerialized]
    public Dictionary<ProtoId<MaterialPrototype>, int>? MoodPaidMaterials;
}
