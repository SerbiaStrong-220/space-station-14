// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Discord;

/// <summary>
/// Sponsorship information received from the Discord integration and synchronized with the client.
/// </summary>
[Serializable, NetSerializable]
public sealed class DiscordSponsorInfo
{
    /// <summary>
    /// The sponsor tiers granted to the player. A player can hold multiple tiers.
    /// </summary>
    public SponsorTier[] Tiers { get; set; } = [];

    /// <summary>
    /// Checks a role using either an exact match or the ordered subscription tiers. Staff roles always require an exact match.
    /// </summary>
    public static bool HasTier(SponsorTier[] tiers, SponsorTier required, bool exact)
    {
        if (!Enum.IsDefined(required) || required == SponsorTier.None)
            return false;

        foreach (var tier in tiers)
        {
            if (!Enum.IsDefined(tier))
                continue;

            if (tier == required)
                return true;

            if (!exact && required >= SponsorTier.Shlopa && tier >= required)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the display color for the given sponsor tier as a CSS hex string, or null if the tier has no assigned color.
    /// </summary>
    public static string? GetTierColor(SponsorTier tier)
    {
        return tier switch
        {
            SponsorTier.Shlopa => "#1f8b4c",
            SponsorTier.BigShlopa => "#d877cf",
            SponsorTier.HugeShlopa => "#ad1457",
            SponsorTier.GoldenShlopa => "#ffd700",
            SponsorTier.CriticalMassShlopa => "#74e7cd",
            _ => null,
        };
    }
}
