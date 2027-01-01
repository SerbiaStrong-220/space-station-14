// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.ExplosionAftermath;

/// <summary>Marks a temporary hearing-loss status effect, not the affected mob.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BlastHearingLossComponent : Component
{
    public static readonly EntProtoId EffectPrototype = "SS220StatusEffectBlastHearingLoss";
}
