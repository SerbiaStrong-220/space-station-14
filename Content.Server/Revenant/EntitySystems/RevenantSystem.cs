using System.Numerics;
using Content.Server.Actions;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Store.Systems;
using Content.Server.SS220.Revenant;
using Content.Shared.Alert;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Eye;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Revenant;
using Content.Shared.Revenant.Components;
using Content.Shared.StatusEffect;
using Content.Shared.Store.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Robust.Server.GameObjects;
using Robust.Shared.Random;
using Content.Server.Projectiles;
using Content.Shared.Projectiles;
using Content.Shared.Mindshield.Components;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AlertsSystem _alerts = default!;
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly PhysicsSystem _physics = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedEyeSystem _eye = default!;
    [Dependency] private readonly StatusEffectsSystem _statusEffects = default!;
    [Dependency] private readonly SharedInteractionSystem _interact = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly StoreSystem _store = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly VisibilitySystem _visibility = default!;
    [Dependency] private readonly ProjectileSystem _projectile = default!; // SS220 fix
    [Dependency] private readonly TurfSystem _turf = default!;

    [Dependency] private RevenantCounterplaySystem _counterplay = default!; //SS220-revenant-update

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RevenantComponent, ComponentStartup>(OnStartup);

        SubscribeLocalEvent<RevenantComponent, DamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<RevenantComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<RevenantComponent, StatusEffectAddedEvent>(OnStatusAdded);
        SubscribeLocalEvent<RevenantComponent, StatusEffectEndedEvent>(OnStatusEnded);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(_ => MakeVisible(true));

        SubscribeLocalEvent<RevenantComponent, GetVisMaskEvent>(OnRevenantGetVis);

        InitializeAbilities();
        //SS220-revenant-update begin
        InitializeHorrorAbilities();
        InitializeSocialAbilities();
        //SS220-revenant-update end
    }

    private void OnRevenantGetVis(Entity<RevenantComponent> ent, ref GetVisMaskEvent args)
    {
        args.VisibilityMask |= (int)VisibilityFlags.Ghost;
    }

    private void OnStartup(EntityUid uid, RevenantComponent component, ComponentStartup args)
    {
        EnsureComp<RevenantCounterplayComponent>(uid); //SS220-revenant-update
        //update the icon
        ChangeEssenceAmount(uid, 0, component, forceUpdate: true); //SS220-revenant-update

        //default the visuals
        _appearance.SetData(uid, RevenantVisuals.Corporeal, false);
        _appearance.SetData(uid, RevenantVisuals.Harvesting, false);
        _appearance.SetData(uid, RevenantVisuals.Stunned, false);

        if (_ticker.RunLevel == GameRunLevel.PostRound && TryComp<VisibilityComponent>(uid, out var visibility))
        {
            _visibility.AddLayer((uid, visibility), (int) VisibilityFlags.Ghost, false);
            _visibility.RemoveLayer((uid, visibility), (int) VisibilityFlags.Normal, false);
            _visibility.RefreshVisibility(uid, visibility);
        }

        //ghost vision
        _eye.RefreshVisibilityMask(uid);
    }

    private void OnStatusAdded(EntityUid uid, RevenantComponent component, StatusEffectAddedEvent args)
    {
        if (args.Key == "Stun")
            _appearance.SetData(uid, RevenantVisuals.Stunned, true);
    }

    private void OnStatusEnded(EntityUid uid, RevenantComponent component, StatusEffectEndedEvent args)
    {
        if (args.Key == "Stun")
            _appearance.SetData(uid, RevenantVisuals.Stunned, false);
    }

    private void OnExamine(EntityUid uid, RevenantComponent component, ExaminedEvent args)
    {
        if (args.Examiner == args.Examined)
        {
            args.PushMarkup(Loc.GetString("revenant-essence-amount",
                ("current", component.Essence.Int()), ("max", component.EssenceRegenCap.Int())));
        }
    }

    private void OnDamage(EntityUid uid, RevenantComponent component, DamageChangedEvent args)
    {
        if (_counterplay.IsDormant(uid) || !HasComp<CorporealComponent>(uid) || args.DamageDelta == null) //SS220-revenant-update
            return;

        var essenceDamage = args.DamageDelta.GetTotal().Float() * component.DamageToEssenceCoefficient * -1;
        ChangeEssenceAmount(uid, essenceDamage, component);
        //SS220-revenant-update begin
        if (!args.DamageIncreased || EntityManager.IsQueuedForDeletion(uid) || _counterplay.IsSuppressed(uid))
            return;
        //SS220-revenant-update end

        // SS220 revenant-stuns-damage-dealer-begin
        if (component.StunTime is null || args.Origin is null || HasComp<MindShieldComponent>(args.Origin))
            return;

        _stun.TryUpdateParalyzeDuration(args.Origin.Value, component.StunTime.Value);
        // SS220 revenant-stuns-damage-dealer-end
    }

    //SS220-revenant-update begin
    public bool ChangeEssenceAmount(EntityUid uid, FixedPoint2 amount, RevenantComponent? component = null,
        bool allowDeath = true, bool regenCap = false, bool forceUpdate = false)
    //SS220-revenant-update end
    {
        if (!Resolve(uid, ref component) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid)) //SS220-revenant-update
            return false;

        //SS220-revenant-update begin
        var newEssence = component.Essence + amount;
        if (!allowDeath && newEssence <= 0)
        //SS220-revenant-update end
            return false;

        //SS220-revenant-update begin
        if (regenCap)
            newEssence = FixedPoint2.Min(newEssence, component.EssenceRegenCap);

        if (!forceUpdate && newEssence > 0 && component.Essence == newEssence)
            return true;

        component.Essence = newEssence;
        //SS220-revenant-update end
        Dirty(uid, component);

        if (TryComp<StoreComponent>(uid, out var store))
            _store.UpdateUserInterface(uid, uid, store);

        _alerts.ShowAlert(uid, component.EssenceAlert);

        if (component.Essence <= 0 && !_counterplay.TryEnterDormancy((uid, component))) //SS220-revenant-update
        {
            Spawn(component.SpawnOnDeathPrototype, Transform(uid).Coordinates);
            QueueDel(uid);
        }
        return true;
    }

    //SS220-revenant-update begin
    /// <summary>
    /// Checks an ability without consuming essence or changing manifestation.
    /// </summary>
    private bool CanUseAbility(EntityUid uid, RevenantComponent component, FixedPoint2 abilityCost)
    //SS220-revenant-update end
    {
        //SS220-revenant-update begin
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) || abilityCost < 0)
            return false;

        if (_counterplay.IsSuppressed(uid))
        {
            _popup.PopupEntity(Loc.GetString("ss220-revenant-suppressed"), uid, uid);
            return false;
        }
        //SS220-revenant-update end

        if (component.Essence <= abilityCost)
        {
            _popup.PopupEntity(Loc.GetString("revenant-not-enough-essence"), uid, uid);
            return false;
        }

        var tileref = _turf.GetTileRef(Transform(uid).Coordinates);
        if (tileref != null)
        {
            if(_physics.GetEntitiesIntersectingBody(uid, (int) CollisionGroup.Impassable).Count > 0)
            {
                _popup.PopupEntity(Loc.GetString("revenant-in-solid"), uid, uid);
                return false;
            }
        }

        return true; //SS220-revenant-update
    }

    //SS220-revenant-update begin
    private bool TryUseAbility(EntityUid uid, RevenantComponent component, FixedPoint2 abilityCost, Vector2 debuffs, bool activateAura = true)
    {
        if (!AreValidDebuffs(debuffs) || !CanUseAbility(uid, component, abilityCost))
            return false;

        return TryApplyValidatedAbility(uid, component, abilityCost, debuffs, activateAura);
    }

    private static bool AreValidDebuffs(Vector2 debuffs)
    {
        return float.IsFinite(debuffs.X) && float.IsFinite(debuffs.Y) && debuffs.X >= 0 && debuffs.Y >= 0;
    }

    /// <summary>
    /// Applies an ability immediately after CanUseAbility and read-only target selection.
    /// Do not call after events that could change the caster's restrictions.
    /// </summary>
    private bool TryApplyValidatedAbility(EntityUid uid, RevenantComponent component, FixedPoint2 abilityCost, Vector2 debuffs, bool activateAura = true)
    {
        if (!AreValidDebuffs(debuffs) || !ChangeEssenceAmount(uid, -abilityCost, component, false))
            return false;

        if (debuffs.Y > 0)
        {
            var duration = TimeSpan.FromSeconds(debuffs.Y);
            if (_statusEffects.TryAddStatusEffect<CorporealComponent>(uid, "Corporeal", duration, false) && activateAura)
                _counterplay.ExtendPassiveAura(uid, duration);
        }
        if (debuffs.X > 0)
            _stun.TryAddStunDuration(uid, TimeSpan.FromSeconds(debuffs.X));
    //SS220-revenant-update end

        return true;
    }

    public void MakeVisible(bool visible)
    {
        var query = EntityQueryEnumerator<RevenantComponent, VisibilityComponent>();
        while (query.MoveNext(out var uid, out _, out var vis))
        {
            if (visible)
            {
                _visibility.AddLayer((uid, vis), (int) VisibilityFlags.Normal, false);
                _visibility.RemoveLayer((uid, vis), (int) VisibilityFlags.Ghost, false);
            }
            else
            {
                _visibility.AddLayer((uid, vis), (int) VisibilityFlags.Ghost, false);
                _visibility.RemoveLayer((uid, vis), (int) VisibilityFlags.Normal, false);

                // SS220 fix begin
                if (TryComp<EmbeddedContainerComponent>(uid, out var embeddedContainer))
                    _projectile.DetachAllEmbedded((uid, embeddedContainer));
                // SS220 fix end
            }
            _visibility.RefreshVisibility(uid, vis);
        }
    }

    /// <summary>
    /// Cools the area around the revenant.
    /// The more essence they have, the colder it gets, up to a certain point.
    /// </summary>
    /// <param name="ent">The revenant entity.</param>
    private void ChillArea(Entity<RevenantComponent> ent)
    {
        var effectiveEssence = Math.Clamp(ent.Comp.Essence.Int(), 0, ent.Comp.ChillUpperBound.Float());
        // Parabolic curve based on essence, more essence = more delta q, flattening as upper bound is reached
        var dQ =
            200 / ent.Comp.ChillScaling.Float() * MathF.Pow(effectiveEssence - ent.Comp.ChillUpperBound.Float(), 2) -
            ent.Comp.ChillScaling.Float();

        if (_atmosphere.GetContainingMixture(ent.Owner, true, true) is { } air)
            _atmosphere.AddHeat(air, dQ);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RevenantComponent>();
        while (query.MoveNext(out var uid, out var rev))
        {
            rev.Accumulator += frameTime;

            if (rev.Accumulator <= 1)
                continue;
            rev.Accumulator -= 1;

            //SS220-revenant-update begin
            if (_counterplay.IsDormant(uid) || _counterplay.IsSuppressed(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;
            //SS220-revenant-update end

            if (rev.Essence < rev.EssenceRegenCap)
            {
                ChangeEssenceAmount(uid, GetEssenceRegen(uid, rev), rev, regenCap: true); //SS220-revenant-update
            }

            ChillArea((uid, rev));
        }
    }
}
