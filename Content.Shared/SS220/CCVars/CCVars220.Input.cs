using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>
    /// Use the original combat indicators instead of SS220's custom visual indicators.
    /// </summary>
    public static readonly CVarDef<bool> ControlVanillaAim =
        CVarDef.Create("control.vanilla_aim", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether is bloom lighting eanbled or not
    /// </summary>
    public static readonly CVarDef<bool> TryToPickUpStorageInSuitContainer =
        CVarDef.Create("smart_equip.try_to_pickup_suitstorage_enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
