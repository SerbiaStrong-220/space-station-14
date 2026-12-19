// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Discord;

[Serializable, NetSerializable]
public sealed class DiscordSponsorInfo
{
    public SponsorTier[] Tiers { get; set; } = Array.Empty<SponsorTier>();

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
