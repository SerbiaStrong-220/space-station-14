// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Discord;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.Ghost;

/// <summary>
/// Defines a selectable observer appearance and the role needed to use it.
/// </summary>
[Prototype]
public sealed partial class GhostThemePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public SpriteSpecifier Sprite = default!;

    [DataField]
    public Color Color = Color.White;

    [DataField]
    public SponsorTier? RequiredTier;

    public static readonly ProtoId<GhostThemePrototype> Default = "GhostClassic";

    /// <summary>
    /// Checks the player's roles. Higher subscription tiers include the lower tiers' themes.
    /// </summary>
    public bool CanUse(SponsorTier[] tiers)
    {
        if (RequiredTier is not { } required)
            return true;

        return DiscordSponsorInfo.HasTier(tiers, required, exact: false);
    }
}
