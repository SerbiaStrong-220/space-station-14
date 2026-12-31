// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Economy.CashStacks;

/// <summary>
/// Marks physical credit stacks that may require legacy denomination normalization.
/// </summary>
[RegisterComponent]
public sealed partial class CashStackNormalizerComponent : Component
{
    // Overflow belongs to this source until the deferred placement completes.
    public int PendingAmount;
    public ProtoId<StackPrototype> PendingType;
    public bool OverflowQueued;
}
