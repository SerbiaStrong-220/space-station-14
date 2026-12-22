// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>
    /// Enables periodic sponsor gift spawning. Existing gifts remain usable when disabled.
    /// </summary>
    public static readonly CVarDef<bool> SponsorGiftsEnabled =
        CVarDef.Create("sponsor_gifts.enabled", true, CVar.SERVERONLY);
}
