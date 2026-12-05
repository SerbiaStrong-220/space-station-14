// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.SS220.Pathology;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.EntityEffects.Effects;

/// <summary>
/// Removes stacks of a pathology while it is at its first level,
/// e.g. medicine treats a damaged organ, but a failed one needs surgery. Never adds the pathology.
/// </summary>
public sealed partial class ReducePathologyStacks : EntityEffectBase<ReducePathologyStacks>
{
    [DataField(required: true)]
    public ProtoId<PathologyPrototype> Pathology;

    /// <summary>
    /// Share of a stack removed by a full metabolism step, the rest is kept until it makes a whole stack.
    /// With the default rate of 0.5u it is a stack for every 5u.
    /// </summary>
    [DataField]
    public FixedPoint2 Stacks = FixedPoint2.New(0.1f);
}
