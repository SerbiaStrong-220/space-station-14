// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Damage.Components;
using Content.Server.Stunnable.Components;
using Content.Shared.Anomaly.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Effects;
using Content.Shared.Electrocution;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Revenant.Components;
using Content.Shared.Slippery;
using Content.Shared.SS220.Damage.Components;
using Content.Shared.SS220.OrigamiBook;
using Content.Shared.SS220.Teleport.Triggers;
using Content.Shared.SS220.Weapons.Ranged.Events;
using Content.Shared.Storage.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Components.Triggers;
using Content.Shared.Weapons.Marker;
using Content.Shared.Weapons.Melee.Balloon;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Revenant;

/// <summary>
/// Moves a small, bounded number of cursed floor objects using ordinary throwing mechanics.
/// No NPC, inventory changes or permanent components are added to the item.
/// </summary>
public sealed partial class RevenantPossessedItemSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private ThrownItemSystem _thrownItems = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedColorFlashEffectSystem _color = default!;
    [Dependency] private RevenantCounterplaySystem _counterplay = default!;

    private const float SeekRadius = 4f;
    private const float OwnerRange = 10f;
    private const float ThrowSpeed = 6f;
    private const float MinimumAttackDistance = 0.9f;
    private const float RetreatDistance = 1.6f;
    private const float AttackOvershoot = 0.75f;
    private const CollisionGroup ObstructionMask = CollisionGroup.ItemMask | CollisionGroup.InteractImpassable;
    private static readonly TimeSpan RetreatDelay = TimeSpan.FromSeconds(0.75);
    private static readonly TimeSpan ThrowInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan InitialWarning = TimeSpan.FromSeconds(1);
    private readonly HashSet<Entity<MobStateComponent>> _targets = [];
    private readonly DamageSpecifier _hitDamage = new() { DamageDict = { ["Blunt"] = 6 } };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RevenantPossessedItemComponent, ThrowDoHitEvent>(OnHit);
        SubscribeLocalEvent<RevenantPossessedItemComponent, StopThrowEvent>(OnStopThrow);
        SubscribeLocalEvent<RevenantPossessedItemComponent, EntGotInsertedIntoContainerMessage>(OnStored);
    }

    /// <summary>
    /// Checks that the item is a loose, ordinary physical object and is not already cursed.
    /// </summary>
    public bool CanPossess(EntityUid item)
    {
        // The native throw system creates a hit fixture only for one-fixture objects.
        return !HasComp<RevenantPossessedItemComponent>(item) && !HasComp<ThrownItemComponent>(item) &&
               TryComp<FixturesComponent>(item, out var fixtures) && fixtures.Fixtures.Count == 1 && TryGetLooseItem(item, out _);
    }

    private bool TryGetLooseItem(EntityUid item, [NotNullWhen(true)] out PhysicsComponent? physics,
        float impendingSpeed = ThrowSpeed)
    {
        physics = null;
        if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item) ||
            !HasComp<ItemComponent>(item) || HasComp<MobStateComponent>(item))
            return false;

        if (_containers.IsEntityInContainer(item) || !TryComp(item, out TransformComponent? xform) || xform.Anchored)
            return false;

        if (!TryComp(item, out physics) ||
            (physics.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) == 0 || !(physics.Mass > 0f))
            return false;

        return !HasAdditionalThrowEffects(item, physics, impendingSpeed);
    }

    /// <summary>
    /// The ordinary throwing system raises native hit, collision and landing events. Reject objects
    /// that would inflict their own damage, disable targets, spill reagents, activate triggers or
    /// otherwise bypass the deliberately limited effects of paranormal throwing. Sounds and
    /// ordinary catching are still allowed.
    /// </summary>
    private bool HasAdditionalThrowEffects(EntityUid item, PhysicsComponent physics, float impendingSpeed)
    {
        if (HasNativeHitEffects(item) || HasNativeContactEffects(item) || HasNativeTriggerEffects(item))
            return true;

        // BaseItem has this component by default (threshold 20, self-damage only).
        // Reject fragile items only when the paranormal impulse could reach their actual threshold.
        return HasComp<DamageableComponent>(item) && TryComp<DamageOnHighSpeedImpactComponent>(item, out var impact) &&
               physics.LinearVelocity.Length() + impendingSpeed >= impact.MinimumSpeed;
    }

    private bool HasNativeHitEffects(EntityUid item)
    {
        return HasComp<GunComponent>(item) || HasComp<ProjectileComponent>(item) ||
               HasComp<DamageOtherOnHitComponent>(item) || HasComp<StaminaDamageOnCollideComponent>(item) ||
               HasComp<EnsnaringComponent>(item) || HasComp<StunOnCollideComponent>(item) ||
               HasComp<EmbeddableProjectileComponent>(item) || HasComp<MeleeThrowOnHitComponent>(item) ||
               HasComp<BalloonPopperComponent>(item) || HasComp<CreamPieComponent>(item) ||
               HasComp<UseDelayOnMeleeHitComponent>(item) ||
               HasComp<OrigamiWeaponComponent>(item);
    }

    private bool HasNativeContactEffects(EntityUid item)
    {
        return HasComp<DamageContactsComponent>(item) ||
               HasComp<StunOnContactComponent>(item) || HasComp<StunsContactsComponent>(item) ||
               HasComp<DamageOnStunContactComponent>(item) || HasComp<ElectrifiedComponent>(item) ||
               HasComp<DamageMarkerOnCollideComponent>(item) || HasComp<IgniteOnCollideComponent>(item) ||
               HasComp<SpeedModifierContactsComponent>(item) || HasComp<FrictionContactsComponent>(item) ||
               HasComp<SlipperyComponent>(item) || HasComp<SlidingComponent>(item) ||
               HasComp<CollisionTeleportTriggerComponent>(item) || HasComp<StoreOnCollideComponent>(item);
    }

    private bool HasNativeTriggerEffects(EntityUid item)
    {
        return HasComp<TriggerOnThrowDoHitComponent>(item) || HasComp<TriggerOnThrownComponent>(item) ||
               HasComp<TriggerOnLandComponent>(item) || HasComp<TriggerOnCollideComponent>(item) ||
               HasComp<TriggerOnTimedCollideComponent>(item) || HasComp<TriggerOnProximityComponent>(item) ||
               HasComp<TriggerOnStepTriggerComponent>(item) || HasComp<TriggerOnSlipComponent>(item) ||
               HasComp<ActiveTimerTriggerComponent>(item) || HasComp<ActiveTwoStageTriggerComponent>(item) ||
               HasComp<DamageOnLandComponent>(item) || HasComp<SpillableComponent>(item) ||
               HasComp<PressurizedSolutionComponent>(item) || HasComp<LightBulbComponent>(item) ||
               HasComp<AnomalyComponent>(item) || HasComp<XenoArtifactComponent>(item);
    }

    /// <summary>
    /// Vortex and Scatter use the same safe-item validation as Poltergeist, immediately before
    /// applying the ordinary physical throw. Cursed items cannot be thrown by another ability.
    /// </summary>
    public bool TryThrowLooseItem(EntityUid item, Vector2 direction, EntityUid revenant)
    {
        return !HasComp<RevenantPossessedItemComponent>(item) && TryThrowItem(item, direction, revenant);
    }

    private bool TryThrowItem(EntityUid item, Vector2 direction, EntityUid revenant,
        bool compensateFriction = true, bool resetVelocity = false)
    {
        if (TerminatingOrDeleted(revenant) || !HasComp<RevenantComponent>(revenant) ||
            HasComp<ThrownItemComponent>(item))
            return false;

        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || direction.LengthSquared() < 0.01f)
            return false;

        if (!TryGetLooseItem(item, out var physics) || !_physics.WakeBody(item, body: physics))
            return false;

        // The curse actively directs the object; do not add another impulse to the remains
        // of a previous attack or push it through an obstacle.
        if (resetVelocity)
            _physics.SetLinearVelocity(item, Vector2.Zero, body: physics);

        _throwing.TryThrow(item, direction, baseThrowSpeed: ThrowSpeed, user: revenant, pushbackRatio: 0f,
            compensateFriction: compensateFriction, recoil: false);
        if (!TryComp<ThrownItemComponent>(item, out var thrown) || thrown.Thrower != revenant)
            return false;

        if (physics.LinearVelocity.LengthSquared() > 0.01f)
            return true;

        _thrownItems.StopThrow(item, thrown);
        return false;
    }

    /// <summary>
    /// A floor object already touching its victim needs room for a new physical collision.
    /// Seek a clear short retreat, never teleport or push through a wall. Retreats are harmless
    /// and do not consume an attack from the curse.
    /// </summary>
    private bool TryRetreat(EntityUid item, EntityUid victim, EntityUid revenant, Vector2 offset)
    {
        var origin = _transform.GetMapCoordinates(item);
        var owner = _transform.GetMapCoordinates(revenant);
        if (origin.MapId != owner.MapId)
            return false;

        var away = offset.LengthSquared() > 0.0001f
            ? -Vector2.Normalize(offset)
            : origin.Position - owner.Position;
        away = away.LengthSquared() > 0.0001f ? Vector2.Normalize(away) : Vector2.UnitX;
        var side = new Vector2(-away.Y, away.X);
        Span<Vector2> candidates = stackalloc Vector2[] { away, side, -side, -away };
        foreach (var candidate in candidates)
        {
            var direction = candidate * RetreatDistance;
            var destination = new MapCoordinates(origin.Position + direction, origin.MapId);
            if (Vector2.DistanceSquared(destination.Position, owner.Position) > OwnerRange * OwnerRange ||
                !_interaction.InRangeUnobstructed(origin, destination, RetreatDistance + 0.1f, ObstructionMask,
                    predicate: entity => entity == item || entity == victim || entity == revenant))
                continue;

            if (TryThrowItem(item, direction, revenant, compensateFriction: false, resetVelocity: true))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Starts a finite curse, with a visible warning before the first throw.
    /// </summary>
    public bool TryPossess(EntityUid item, EntityUid revenant, TimeSpan duration, int throws)
    {
        if (duration <= TimeSpan.Zero || throws <= 0 || !CanPossess(item))
            return false;

        AddComp(item, new RevenantPossessedItemComponent
        {
            Revenant = revenant,
            Expires = _timing.CurTime + duration,
            NextThrow = _timing.CurTime + InitialWarning,
            ThrowsLeft = throws,
        });
        _popup.PopupEntity(Loc.GetString("revenant-poltergeist-item"), item, PopupType.MediumCaution);
        _color.RaiseEffect(Color.MediumPurple, [item], Filter.Pvs(item));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RevenantPossessedItemComponent, TransformComponent>();
        while (query.MoveNext(out var item, out var curse, out var xform))
        {
            if (curse.Expires <= now || !HasComp<RevenantComponent>(curse.Revenant) ||
                TerminatingOrDeleted(curse.Revenant) || _counterplay.IsDormant(curse.Revenant))
            {
                RemCompDeferred(item, curse);
                continue;
            }

            if (curse.NextThrow > now)
                continue;

            curse.NextThrow = now + ThrowInterval;
            if (curse.ThrowsLeft <= 0 ||
                !xform.Coordinates.TryDistance(EntityManager, Transform(curse.Revenant).Coordinates, out var ownerDistance) ||
                ownerDistance > OwnerRange)
            {
                RemCompDeferred(item, curse);
                continue;
            }

            if (!TryGetLooseItem(item, out _) || _counterplay.IsSuppressed(curse.Revenant))
            {
                RemCompDeferred(item, curse);
                continue;
            }

            if (HasComp<ThrownItemComponent>(item))
                continue;

            _targets.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, SeekRadius, _targets,
                LookupFlags.Dynamic | LookupFlags.Sundries);
            EntityUid? target = null;
            var nearest = SeekRadius;
            foreach (var other in _targets)
            {
                if (other.Owner == curse.Revenant || !_mobState.IsAlive(other.Owner) ||
                    HasComp<RevenantComponent>(other.Owner) || _containers.IsEntityInContainer(other.Owner) ||
                    !xform.Coordinates.TryDistance(EntityManager, Transform(other.Owner).Coordinates, out var distance) ||
                    distance >= nearest || !_interaction.InRangeUnobstructed(item, other.Owner, SeekRadius,
                        ObstructionMask))
                    continue;

                nearest = distance;
                target = other.Owner;
            }

            if (target is not { } victim)
                continue;

            var offset = _transform.GetWorldPosition(victim) - _transform.GetWorldPosition(item);
            curse.CanHit = false;
            if (offset.LengthSquared() < MinimumAttackDistance * MinimumAttackDistance)
            {
                if (TryRetreat(item, victim, curse.Revenant, offset))
                    curse.NextThrow = now + RetreatDelay;

                continue;
            }

            // Friction compensation shortens the airborne part of a standard throw. A curse
            // must remain an actual thrown object until it reaches the target, rather than
            // harmlessly sliding the last part of the distance after its hit fixture is gone.
            var direction = Vector2.Normalize(offset) * (offset.Length() + AttackOvershoot);
            if (TryThrowItem(item, direction, curse.Revenant, compensateFriction: false, resetVelocity: true))
            {
                curse.ThrowsLeft--;
                curse.CanHit = true;
                _color.RaiseEffect(Color.MediumPurple, [item], Filter.Pvs(item));
            }
        }
        _targets.Clear();
    }

    private void OnStored(Entity<RevenantPossessedItemComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        RemCompDeferred(ent, ent.Comp);
        ent.Comp.CanHit = false;
    }

    private void OnStopThrow(Entity<RevenantPossessedItemComponent> ent, ref StopThrowEvent args)
    {
        if (args.User != ent.Comp.Revenant)
            return;

        ent.Comp.CanHit = false;
        // A possessed object arrests its paranormal impulse at the end of the throw.
        // This keeps it nearby even in zero gravity; normal items keep their vanilla physics.
        if (TryGetLooseItem(ent, out var physics, impendingSpeed: 0f))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: physics);
    }

    private void OnHit(Entity<RevenantPossessedItemComponent> ent, ref ThrowDoHitEvent args)
    {
        var revenant = ent.Comp.Revenant;
        if (!ent.Comp.CanHit || args.Component.Thrower != revenant || ent.Comp.Expires <= _timing.CurTime)
            return;

        if (TerminatingOrDeleted(revenant) || !HasComp<RevenantComponent>(revenant))
            return;

        if (args.Target == revenant || TerminatingOrDeleted(args.Target) ||
            !_mobState.IsAlive(args.Target) || HasComp<RevenantComponent>(args.Target))
            return;

        if (!TryGetLooseItem(ent, out var physics, impendingSpeed: 0f) || _counterplay.IsSuppressed(revenant))
            return;

        ent.Comp.CanHit = false;
        _physics.SetLinearVelocity(ent, Vector2.Zero, body: physics);
        var block = new ThrowableProjectileBlockAttemptEvent(new DamageSpecifier(_hitDamage), ent.Owner);
        RaiseLocalEvent(args.Target, ref block);
        if (!block.Cancelled && block.Damage is { } damage)
            _damage.TryChangeDamage(args.Target, damage, origin: ent.Comp.Revenant);
    }
}
