// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.SS220.Discord;

namespace Content.Shared.Humanoid.Prototypes;

public sealed partial class SpeciesPrototype
{
    [DataField]
    public SponsorTier RequiredSponsorTier { get; private set; }

    public bool RequiresSponsor => RequiredSponsorTier != SponsorTier.None;

    public bool HasRequiredSponsorTier(SponsorTier[]? tiers)
    {
        return !RequiresSponsor || tiers?.Any(tier => tier >= RequiredSponsorTier) == true;
    }
}
