// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class CCVars
{
    /// <summary>Enables separate knockback and hearing loss for mobs caught in an explosion.</summary>
    public static readonly CVarDef<bool> ExplosionMobEffects =
        CVarDef.Create("explosion.mob_effects", true, CVar.SERVERONLY);

    /// <summary>Minimum local blast intensity required for mob effects.</summary>
    public static readonly CVarDef<float> ExplosionMobMinimumIntensity =
        CVarDef.Create("explosion.mob_minimum_intensity", 1f, CVar.SERVERONLY);

    /// <summary>Minimum actual damage from a single explosion required for knockback and knockdown.</summary>
    public static readonly CVarDef<float> ExplosionMobMinimumDamage =
        CVarDef.Create("explosion.mob_minimum_damage", 50f, CVar.SERVERONLY);

    /// <summary>Seconds of knockdown or zero-gravity stun after knockback. Zero disables it.</summary>
    public static readonly CVarDef<float> ExplosionMobKnockdownDuration =
        CVarDef.Create("explosion.mob_knockdown_duration", 3f, CVar.SERVERONLY);

    /// <summary>Seconds of screen darkening above the damage threshold. Zero disables it.</summary>
    public static readonly CVarDef<float> ExplosionMobFlashDuration =
        CVarDef.Create("explosion.mob_flash_duration", 1.5f, CVar.SERVERONLY);

    /// <summary>Target throw distance in tiles per square root of local intensity.</summary>
    public static readonly CVarDef<float> ExplosionMobKnockbackScale =
        CVarDef.Create("explosion.mob_knockback_scale", 0.6f, CVar.SERVERONLY);

    /// <summary>Caps the target throw distance. Collisions and surface friction still affect movement.</summary>
    public static readonly CVarDef<float> ExplosionMobMaxKnockback =
        CVarDef.Create("explosion.mob_max_knockback", 6f, CVar.SERVERONLY);

    /// <summary>Hearing loss duration in seconds per square root of local intensity.</summary>
    public static readonly CVarDef<float> ExplosionHearingLossScale =
        CVarDef.Create("explosion.hearing_loss_scale", 2f, CVar.SERVERONLY);

    /// <summary>Maximum hearing loss duration in seconds from a single blast.</summary>
    public static readonly CVarDef<float> ExplosionMaxHearingLossDuration =
        CVarDef.Create("explosion.max_hearing_loss_duration", 12f, CVar.SERVERONLY);

    /// <summary>Also hides local speech and received radio messages while hearing is lost.</summary>
    public static readonly CVarDef<bool> ExplosionHearingLossHideChat =
        CVarDef.Create("explosion.hearing_loss_hide_chat", true, CVar.SERVERONLY);
}
