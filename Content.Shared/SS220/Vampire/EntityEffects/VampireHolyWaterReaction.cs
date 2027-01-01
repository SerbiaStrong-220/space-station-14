// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.EntityEffects;

namespace Content.Shared.SS220.Vampire.EntityEffects;

/// <summary>
/// Bloodstream reaction. The native metabolizer scales a normal 0.5-unit tick for partial doses.
/// The base guidebook method deliberately returns no public reagent description.
/// </summary>
public sealed partial class VampireHolyWaterReaction : EntityEffectBase<VampireHolyWaterReaction>
{
    [DataField]
    public float Units = 0.5f;
}
