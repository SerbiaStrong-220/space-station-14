// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Buckle.Components;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.Flash.Components;
using Content.Shared.Inventory;
using Content.Shared.Gravity;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Components;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using LegacyStatusEffectsSystem = Content.Shared.StatusEffect.StatusEffectsSystem;

namespace Content.Server.SS220.ExplosionAftermath;

public sealed partial class ExplosionAftermathSystem : EntitySystem
{
    internal const float ThrowSpeedPerTile = 3f;

    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private LegacyStatusEffectsSystem _flashStatus = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    private TimeSpan _knockdownDuration;
    private TimeSpan _flashDuration;
    private bool _enabled;
    private float _minimumIntensity;
    private float _minimumDamage;
    private float _knockbackScale;
    private float _maximumKnockback;
    private float _hearingLossScale;
    private float _maximumHearingLossDuration;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_config, CCVars.ExplosionMobEffects, value => _enabled = value, true);
        Subs.CVar(_config, CCVars.ExplosionMobMinimumIntensity, value => _minimumIntensity = value, true);
        Subs.CVar(_config, CCVars.ExplosionMobMinimumDamage, value => _minimumDamage = value, true);
        Subs.CVar(_config, CCVars.ExplosionMobKnockbackScale, value => _knockbackScale = value, true);
        Subs.CVar(_config, CCVars.ExplosionMobMaxKnockback, value => _maximumKnockback = value, true);
        Subs.CVar(_config, CCVars.ExplosionHearingLossScale, value => _hearingLossScale = value, true);
        Subs.CVar(_config, CCVars.ExplosionMaxHearingLossDuration, value => _maximumHearingLossDuration = value, true);

        Subs.CVar(_config, CCVars.ExplosionMobKnockdownDuration, value => _knockdownDuration = GetDuration(value), true);
        Subs.CVar(_config, CCVars.ExplosionMobFlashDuration, value => _flashDuration = GetDuration(value), true);

        SubscribeLocalEvent<MobStateComponent, ExplosionExposureEvent>(OnExplosionExposure);
        SubscribeLocalEvent<MobStateComponent, ExplosionKnockbackEvent>(OnExplosionKnockback);
        InitializeChat();
    }

    private static TimeSpan GetDuration(float seconds)
    {
        return seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.Zero;
    }

    private void OnExplosionExposure(Entity<MobStateComponent> ent, ref ExplosionExposureEvent args)
    {
        if (!_enabled || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || IsPaused(ent))
            return;

        // Mob throws use their own limits, even when the debris pass is disabled for a large explosion.
        args.ThrowDistance = 0f;

        if (!float.IsFinite(args.Intensity) || args.Intensity <= 0f || args.Intensity < _minimumIntensity)
            return;

        var strength = MathF.Sqrt(args.Intensity);
        var duration = MathF.Min(_hearingLossScale * strength, _maximumHearingLossDuration);
        if (duration > 0f)
            _status.TryUpdateStatusEffectDuration(ent, BlastHearingLossComponent.EffectPrototype, TimeSpan.FromSeconds(duration));

        if (args.DamageTaken < _minimumDamage)
            return;

        // Reuse the flashbang visual without applying its slowdown or flash-immunity checks.
        // The native flash overlay still uses the legacy status-effect API.
        if (_flashDuration > TimeSpan.Zero)
            _flashStatus.TryAddStatusEffect<FlashedComponent>(ent, "Flashed", _flashDuration, true);

        var xform = Transform(ent);
        if (xform.Anchored || xform.MapID != args.Epicenter.MapId || _containers.IsEntityInContainer(ent.Owner))
            return;

        if (TryComp<BuckleComponent>(ent, out var buckle) && buckle.BuckledTo != null)
            return;

        var slots = _inventory.GetSlotEnumerator(ent.Owner, SlotFlags.FEET);
        while (slots.NextItem(out var item))
        {
            if (TryComp<MagbootsComponent>(item, out var magboots)
                && _toggle.IsActivated(item)
                && (!magboots.RequiresGrid || _gravity.EntityOnGravitySupportingGridOrMap(ent.Owner)))
            {
                return;
            }
        }

        args.ThrowDistance = MathF.Max(0f, MathF.Min(_knockbackScale * strength, _maximumKnockback));
        args.MaximumThrowSpeed = MathF.Max(1f, _maximumKnockback * ThrowSpeedPerTile);
    }

    private void OnExplosionKnockback(Entity<MobStateComponent> ent, ref ExplosionKnockbackEvent args)
    {
        if (_knockdownDuration == TimeSpan.Zero || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        // Native knockdown is forbidden in weightlessness; stun still blocks control and drops held items.
        if (_gravity.IsWeightless(ent.Owner))
            _stun.TryUpdateStunDuration(ent.Owner, _knockdownDuration);
        else
            _stun.TryKnockdown(ent.Owner, _knockdownDuration, drop: true);
    }
}
