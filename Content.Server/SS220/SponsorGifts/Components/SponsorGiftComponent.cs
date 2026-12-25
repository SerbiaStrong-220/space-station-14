// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;

namespace Content.Server.SS220.SponsorGifts.Components;

/// <summary>
/// Selects one paid sponsor reward before the entity's SingleUseStorage initial fill.
/// Contains no storage logic; an entity without SingleUseStorage is ignored by the reward provider.
/// </summary>
[RegisterComponent]
public sealed partial class SponsorGiftComponent : Component
{
    /// <summary>
    /// Reward prototypes excluded from this gift after collecting all paid loadouts and vendor rewards.
    /// Exclusions affect only the gift pool, not the availability of these items through their original sources.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> ExcludedRewards = [];
}
