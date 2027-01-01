// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>
    /// Enables periodic sponsor gift spawning on the server without restarting the round.
    /// Existing gifts remain usable when disabled. Re-enabling starts a full per-station interval,
    /// so overdue batches are not spawned immediately. Does not affect manual gift spawning.
    /// </summary>
    public static readonly CVarDef<bool> SponsorGiftsEnabled =
        CVarDef.Create("sponsor_gifts.enabled", true, CVar.SERVERONLY);
}
