// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Atmos.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.SS220.Actions;
using Content.Shared.Standing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Actions;

/// <summary>
/// Channels one narrow line of fire. Each exposed entity receives at most one hit per pulse;
/// the client draws an independent moving stream without projectiles or explosions. Residual fire is
/// limited to unique tiles reached by a cast.
/// </summary>
public sealed partial class DragonBreathSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ActionTimelineSystem _timeline = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IMapManager _mapManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private const float MaxRange = 10f;
    private const float MaxLineWidth = 1.5f;
    private const float TrailStart = 0.75f;
    private const float TrailStep = 0.5f;
    /// <summary>Maximum number of unique trail tiles placed by a single cast.</summary>
    public const int MaxTrailTilesPerCast = 40;
    private static readonly TimeSpan TrailUpdateInterval = TimeSpan.FromSeconds(0.2);
    private TimeSpan _nextTrailUpdate;
    private readonly HashSet<Entity<FlammableComponent>> _trailTargets = new();
    private static readonly EntProtoId BreathGlow = "EffectDragonBreathGlow";
    private static readonly EntProtoId BreathTrail = "EffectDragonBreathTrail";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DragonBreathComponent, ActionValidateEvent>(OnValidate);
        SubscribeLocalEvent<DragonBreathActionEvent>(OnBreath);
        SubscribeNetworkEvent<DragonBreathAimEvent>(OnAim);
        SubscribeLocalEvent<ActiveDragonBreathComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ActionTimelineEndedEvent>(OnTimelineEnded);
    }

    private void OnValidate(Entity<DragonBreathComponent> ent, ref ActionValidateEvent args)
    {
        if (args.Invalid)
            return;

        if (!IsValid(ent.Comp) || !CanBreathe(args.User) || HasComp<ActiveDragonBreathComponent>(args.User))
        {
            args.Invalid = true;
            return;
        }

        if (args.Input.EntityCoordinatesTarget is not { } target ||
            !float.IsFinite(target.X) || !float.IsFinite(target.Y))
        {
            args.Invalid = true;
            return;
        }

        if (!TryGetEntity(target.NetEntity, out var anchor) || !IsWorldAimAnchor(anchor.Value))
        {
            args.Invalid = true;
            return;
        }

        args.Invalid = !TryGetAim(args.User, new EntityCoordinates(anchor.Value, target.Position), out _, out _);
    }

    private void OnBreath(DragonBreathActionEvent args)
    {
        if (args.Handled || !TryComp<DragonBreathComponent>(args.Action, out var breath))
            return;

        if (!TryComp<ActionComponent>(args.Action, out var action) ||
            action.AttachedEntity != args.Performer || !action.Enabled)
        {
            return;
        }

        if (!IsValid(breath) || !CanBreathe(args.Performer) || HasComp<ActiveDragonBreathComponent>(args.Performer))
            return;

        if (!_timeline.IsRunning(args.Performer, args.Action) || !IsWorldAimAnchor(args.Target.EntityId))
            return;

        if (!TryGetAim(args.Performer, args.Target, out var origin, out var direction))
            return;

        var now = _timing.CurTime;
        var active = new ActiveDragonBreathComponent
        {
            Action = args.Action,
            Target = _transform.ToCoordinates(_transform.ToMapCoordinates(args.Target)),
            Direction = direction,
            Map = origin.MapId,
            EndsAt = now + breath.Duration,
            NextPulse = now + breath.Interval,
            NextAimUpdate = now,
            Damage = new DamageSpecifier { DamageDict = new() { ["Heat"] = breath.HeatDamage } },
        };
        AddComp(args.Performer, active);
        args.Handled = true;
        var stream = EnsureComp<DragonBreathStreamComponent>(args.Performer);
        stream.Action = GetNetEntity(args.Action.Owner);
        stream.Direction = direction;
        stream.Range = breath.Range;
        stream.LineWidth = breath.LineWidth;
        stream.ParticleSpeed = breath.ParticleSpeed;
        stream.ParticleInterval = breath.ParticleInterval;
        stream.ParticlesPerEmission = breath.ParticlesPerEmission;
        stream.EndsAt = active.EndsAt;
        Dirty(args.Performer, stream);
        var glow = SpawnAttachedTo(BreathGlow, new EntityCoordinates(args.Performer, Vector2.Zero));
        if (!IsCurrent(args.Performer, active))
        {
            QueueDel(glow);
            return;
        }

        active.Glow = glow;
        var audio = _audio.PlayPvs(breath.StreamSound, args.Performer, AudioParams.Default.WithLoop(true))?.Entity;
        if (!IsCurrent(args.Performer, active))
        {
            _audio.Stop(audio);
            return;
        }

        active.AudioStream = audio;
        Pulse(args.Performer, active, breath, origin, direction);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveDragonBreathComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (now >= active.EndsAt)
            {
                RemComp(uid, active);
                continue;
            }

            if (!TryGetBreath(uid, active, out var breath) ||
                !TryGetAim(uid, active.Target, out var origin, out var direction, active.Direction) ||
                origin.MapId != active.Map)
            {
                RemComp(uid, active);
                _timeline.Cancel(uid, active.Action);
                continue;
            }

            UpdateDirection(uid, active, direction);

            if (now < active.NextPulse)
                continue;

            // Do not deliver a burst of missed hits if the server is late.
            active.NextPulse += breath.Interval;
            if (active.NextPulse <= now)
            {
                active.NextPulse = now + breath.Interval;
            }

            Pulse(uid, active, breath, origin, direction);
        }

        UpdateTrails(now);
    }

    private bool TryGetBreath(EntityUid performer, ActiveDragonBreathComponent active, out DragonBreathComponent breath)
    {
        breath = default!;
        if (!IsCurrent(performer, active) || !CanBreathe(performer))
            return false;

        if (!TryComp<DragonBreathComponent>(active.Action, out var current) || !IsValid(current))
            return false;

        breath = current;
        return true;
    }

    private void OnAim(DragonBreathAimEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is { } performer)
        {
            TryUpdateAim(performer, args.Action, args.EndsAt, args.Target);
        }
    }

    /// <summary>
    /// Updates an existing breath from the controlling performer. The cast identity, owner,
    /// expiry, current state, same-map world coordinates and update rate must all be valid.
    /// Does not perform the action or deal damage.
    /// </summary>
    public bool TryUpdateAim(EntityUid performer, NetEntity action, TimeSpan castEndsAt, NetCoordinates target)
    {
        var now = _timing.CurTime;
        if (!TryComp<ActiveDragonBreathComponent>(performer, out var active))
            return false;

        if (active.EndsAt != castEndsAt || now >= active.EndsAt || now < active.NextAimUpdate)
            return false;

        if (!TryGetEntity(action, out var requestedAction) || requestedAction != active.Action)
            return false;

        if (!_timeline.IsRunning(performer, active.Action))
            return false;

        // Limit even malformed updates for the current cast before running the expensive checks.
        active.NextAimUpdate = now + DragonBreathAimEvent.UpdateInterval;
        if (!CanBreathe(performer) || !IsCurrent(performer, active))
            return false;

        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y))
            return false;

        if (!TryGetEntity(target.NetEntity, out var anchor) || !IsWorldAimAnchor(anchor.Value))
            return false;

        // Only map/grid-relative cursor coordinates are accepted, never moving mob/item anchors.
        var position = new EntityCoordinates(anchor.Value, target.Position);
        if (!TryGetAim(performer, position, out var origin, out var direction) || origin.MapId != active.Map)
        {
            return false;
        }

        active.Target = _transform.ToCoordinates(_transform.ToMapCoordinates(position));
        UpdateDirection(performer, active, direction);
        return true;
    }

    private void UpdateDirection(EntityUid performer, ActiveDragonBreathComponent active, Vector2 direction)
    {
        active.Direction = direction;
        _timeline.TrySetFacingDirection(performer, active.Action, direction);

        // Replicate significant aim changes only. Emission timing stays entirely on the client.
        if (TryComp<DragonBreathStreamComponent>(performer, out var stream) &&
            Vector2.Dot(stream.Direction, direction) < 0.999f)
        {
            stream.Direction = direction;
            Dirty(performer, stream);
        }
    }

    /// <summary>Limits prototype settings so one channel has bounded range, pulse rate and duration.</summary>
    public static bool IsValid(DragonBreathComponent breath)
    {
        return breath.Duration > TimeSpan.Zero && breath.Duration <= TimeSpan.FromSeconds(5) &&
               breath.Interval >= TimeSpan.FromSeconds(0.1) && breath.Interval <= breath.Duration &&
               float.IsFinite(breath.Range) && breath.Range > 0 && breath.Range <= MaxRange &&
               float.IsFinite(breath.LineWidth) && breath.LineWidth > 0 && breath.LineWidth <= MaxLineWidth &&
               float.IsFinite(breath.HeatDamage) && breath.HeatDamage > 0 &&
               float.IsFinite(breath.FireStacks) && breath.FireStacks >= 0 &&
               float.IsFinite(breath.ParticleSpeed) && breath.ParticleSpeed is >= 8f and <= 25f &&
               breath.ParticleInterval >= TimeSpan.FromSeconds(0.035) &&
               breath.ParticleInterval <= TimeSpan.FromSeconds(0.2) &&
               breath.ParticlesPerEmission is >= 1 and <= 12;
    }

    private bool IsWorldAimAnchor(EntityUid anchor)
    {
        return !TerminatingOrDeleted(anchor) && !EntityManager.IsQueuedForDeletion(anchor) &&
               (HasComp<MapComponent>(anchor) || HasComp<MapGridComponent>(anchor));
    }

    private bool CanBreathe(EntityUid performer)
    {
        if (TerminatingOrDeleted(performer) || EntityManager.IsQueuedForDeletion(performer))
            return false;

        if (HasComp<PacifiedComponent>(performer) || _container.IsEntityOrParentInContainer(performer))
            return false;

        if (_standing.IsDown(performer) || !_blocker.CanConsciouslyPerformAction(performer))
            return false;

        return _blocker.CanInteract(performer, null) && _blocker.CanAttack(performer);
    }

    private bool TryGetAim(EntityUid caster, EntityCoordinates target, out MapCoordinates origin, out Vector2 direction, Vector2? fallback = null)
    {
        origin = default;
        direction = default;
        if (TerminatingOrDeleted(caster) || !target.IsValid(EntityManager) || TerminatingOrDeleted(target.EntityId) ||
            !TryComp(caster, out TransformComponent? xform))
        {
            return false;
        }

        origin = _transform.GetMapCoordinates(caster, xform);
        var destination = _transform.ToMapCoordinates(target);
        var delta = destination.Position - origin.Position;
        var lengthSquared = delta.LengthSquared();
        if (destination.MapId != origin.MapId || origin.MapId == MapId.Nullspace ||
            !float.IsFinite(lengthSquared))
        {
            return false;
        }

        // The performer can move over the last accepted cursor point. Keep the last direction
        // until another valid cursor position arrives instead of cancelling the entire stream.
        if (lengthSquared <= 0.0001f)
        {
            if (fallback is not { } lastDirection)
            {
                return false;
            }

            direction = lastDirection;
            return true;
        }

        direction = delta / MathF.Sqrt(lengthSquared);
        return true;
    }

    private bool IsCurrent(EntityUid performer, ActiveDragonBreathComponent active)
    {
        if (TerminatingOrDeleted(performer) || EntityManager.IsQueuedForDeletion(performer))
            return false;

        if (!TryComp<ActiveDragonBreathComponent>(performer, out var component) ||
            !ReferenceEquals(component, active) || active.LifeStage >= ComponentLifeStage.Stopping)
        {
            return false;
        }

        // A reactive hit may synchronously cancel the timeline or detach the action.
        if (!_timeline.IsRunning(performer, active.Action))
            return false;

        return TryComp<ActionComponent>(active.Action, out var action) &&
               action.Enabled && action.AttachedEntity == performer;
    }

    private void Pulse(EntityUid performer, ActiveDragonBreathComponent active, DragonBreathComponent breath,
        MapCoordinates origin, Vector2 direction)
    {
        // The centerline stops at the nearest wall or closed door. A narrow broadphase box
        // avoids querying the entire circle, and each eligible entity is processed at most once.
        var ray = new CollisionRay(origin.Position, direction, (int) DragonBreathComponent.ObstructionMask);
        // Request all intersections so the physics query sorts the nearest obstruction first.
        var hit = _physics.IntersectRayWithPredicate(origin.MapId, ray, performer,
            static (entity, source) => entity == source, breath.Range, returnOnFirstHit: false).FirstOrDefault();
        var blocker = hit.HitEntity;
        var length = blocker.IsValid() ? (hit.HitPos - origin.Position).Length() : breath.Range;
        // A struck wall or closed door takes its normal resisted heat damage; nothing behind it
        // is exposed by this pulse, even if the obstruction is destroyed by the hit.
        if (blocker.IsValid() && !TerminatingOrDeleted(blocker) &&
            !EntityManager.IsQueuedForDeletion(blocker) && !_container.IsEntityOrParentInContainer(blocker))
        {
            ApplyHit(performer, active, breath, blocker);
        }
        if (length <= 0f || !IsCurrent(performer, active))
            return;

        var end = origin.Position + direction * length;
        var halfWidth = breath.LineWidth / 2f;
        var bounds = new Box2(Vector2.Min(origin.Position, end), Vector2.Max(origin.Position, end)).Enlarged(halfWidth);
        active.Targets.Clear();
        _lookup.GetEntitiesIntersecting(origin.MapId, bounds, active.Targets, LookupFlags.Uncontained);
        foreach (var uid in active.Targets)
        {
            if (!IsCurrent(performer, active))
                return;

            if (uid == performer || uid == blocker || TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid) || _container.IsEntityOrParentInContainer(uid) ||
                (!HasComp<DamageableComponent>(uid) && !HasComp<FlammableComponent>(uid)) ||
                !TryComp(uid, out TransformComponent? xform))
            {
                continue;
            }

            var position = _transform.GetMapCoordinates(uid, xform);
            var delta = position.Position - origin.Position;
            var along = Vector2.Dot(delta, direction);
            var lateral = MathF.Abs(direction.X * delta.Y - direction.Y * delta.X);
            // The individual visibility check also prevents the narrow line leaking around a wall's edge.
            if (position.MapId != origin.MapId || along <= 0.001f || along > length || lateral > halfWidth ||
                delta.LengthSquared() > breath.Range * breath.Range ||
                !_interaction.InRangeUnobstructed(origin, position, breath.Range, DragonBreathComponent.ObstructionMask,
                    predicate: entity => entity == performer || entity == uid))
            {
                continue;
            }

            ApplyHit(performer, active, breath, uid);
        }

        active.Targets.Clear();
        SpawnTrail(performer, active, breath.Range, origin, direction, length);
    }

    private void ApplyHit(EntityUid performer, ActiveDragonBreathComponent active, DragonBreathComponent breath, EntityUid target)
    {
        if (HasComp<DamageableComponent>(target))
            _damageable.TryChangeDamage(target, active.Damage, origin: performer);
        if (!IsCurrent(performer, active) || TerminatingOrDeleted(target) ||
            EntityManager.IsQueuedForDeletion(target) || breath.FireStacks <= 0 ||
            !TryComp<FlammableComponent>(target, out var flammable))
        {
            return;
        }

        _flammable.AdjustFireStacks(target, breath.FireStacks, flammable);
        _flammable.Ignite(target, performer, flammable, ignitionSourceUser: performer);
    }

    /// <summary>Places short-lived ignition patches on intact grid tiles along the unobstructed line.</summary>
    private void SpawnTrail(EntityUid performer, ActiveDragonBreathComponent active, float range,
        MapCoordinates origin, Vector2 direction, float length)
    {
        for (var distance = TrailStart; distance < length; distance += TrailStep)
        {
            if (active.TrailTiles.Count >= MaxTrailTilesPerCast || !IsCurrent(performer, active))
                return;

            var sample = origin.Position + direction * distance;
            if (!_mapManager.TryFindGridAt(origin.MapId, sample, out var gridUid, out var grid))
                continue;

            var indices = _map.WorldToTile(gridUid, grid, sample);
            if (active.TrailTiles.Contains((gridUid, indices)) ||
                !_map.TryGetTileRef(gridUid, grid, indices, out var tile) || tile.Tile.IsEmpty)
            {
                continue;
            }

            // A sample can touch the edge of a tile whose center is behind an obstruction.
            // Verify the actual patch location, not only the sample, before placing it.
            var coordinates = _map.GridTileToLocal(gridUid, grid, indices);
            var center = _transform.ToMapCoordinates(coordinates);
            var offset = center.Position - origin.Position;
            var along = Vector2.Dot(offset, direction);
            if (along <= 0.6f || along > length || center.MapId != origin.MapId ||
                !_interaction.InRangeUnobstructed(origin, center, range, DragonBreathComponent.ObstructionMask,
                    predicate: entity => entity == performer))
            {
                continue;
            }

            active.TrailTiles.Add((gridUid, indices));
            var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, indices);
            var exists = false;
            while (anchored.MoveNext(out var existing))
            {
                if (existing is { } uid && !TerminatingOrDeleted(uid) && MetaData(uid).EntityPrototype?.ID == BreathTrail.Id)
                {
                    exists = true;
                    break;
                }
            }

            // Deduplicate even across multiple dragons. Existing fire expires on its own schedule.
            if (!exists)
            {
                var spawned = Spawn(BreathTrail, coordinates);
                if (TryComp<DragonBreathTrailComponent>(spawned, out var trail))
                    trail.Caster = performer;
            }
        }
    }

    /// <summary>
    /// Residual fire is authoritative and works for any flammable entity entering the tile, including
    /// stationary arrivals. A fixed low-rate query avoids dependence on a physics contact event;
    /// each already-exposed entity is ignored for the rest of the patch's short lifetime.
    /// </summary>
    private void UpdateTrails(TimeSpan now)
    {
        if (now < _nextTrailUpdate)
            return;

        _nextTrailUpdate = now + TrailUpdateInterval;
        var trails = EntityQueryEnumerator<DragonBreathTrailComponent, TransformComponent>();
        while (trails.MoveNext(out var uid, out var trail, out var xform))
        {
            if (EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (!xform.Anchored || xform.GridUid is not { } gridUid ||
                TerminatingOrDeleted(gridUid) || EntityManager.IsQueuedForDeletion(gridUid) ||
                !TryComp<MapGridComponent>(gridUid, out var grid))
            {
                // The tile was removed or the patch lost its supporting grid.
                QueueDel(uid);
                continue;
            }

            var origin = _transform.GetMapCoordinates(uid, xform);
            var tile = _map.WorldToTile(gridUid, grid, origin.Position);
            _trailTargets.Clear();
            var radius = grid.TileSize * 0.75f;
            _lookup.GetEntitiesInRange(origin, radius, _trailTargets, LookupFlags.Uncontained);
            foreach (var target in _trailTargets)
            {
                var targetUid = target.Owner;
                if (trail.IgnitedTargets.Contains(targetUid) || TerminatingOrDeleted(targetUid) ||
                    EntityManager.IsQueuedForDeletion(targetUid) ||
                    _container.IsEntityOrParentInContainer(targetUid) || !TryComp(targetUid, out TransformComponent? targetXform))
                {
                    continue;
                }

                var position = _transform.GetMapCoordinates(targetUid, targetXform);
                if (position.MapId != origin.MapId || _map.WorldToTile(gridUid, grid, position.Position) != tile)
                    continue;
                if (!_interaction.InRangeUnobstructed(origin, position, radius, DragonBreathComponent.ObstructionMask,
                        predicate: entity => entity == targetUid))
                {
                    continue;
                }

                trail.IgnitedTargets.Add(targetUid);
                _flammable.AdjustFireStacks(targetUid, trail.FireStacks, target.Comp);
                EntityUid? caster = trail.Caster;
                if (caster is { } source && (TerminatingOrDeleted(source) || EntityManager.IsQueuedForDeletion(source)))
                    caster = null;

                _flammable.Ignite(targetUid, uid, target.Comp, ignitionSourceUser: caster);
                if (TerminatingOrDeleted(uid))
                    break;
            }
        }
        _trailTargets.Clear();
    }

    private void OnTimelineEnded(ref ActionTimelineEndedEvent args)
    {
        if (TerminatingOrDeleted(args.Performer) || !TryComp<ActiveDragonBreathComponent>(args.Performer, out var active))
            return;

        if (active.Action != args.Action || active.LifeStage >= ComponentLifeStage.Stopping)
            return;

        // Stop the stream immediately when its owning timeline is cancelled or completes.
        RemComp(args.Performer, active);
    }

    private void OnShutdown(Entity<ActiveDragonBreathComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
        {
            RemComp<DragonBreathStreamComponent>(ent.Owner);
        }

        if (ent.Comp.Glow is { } glow)
        {
            QueueDel(glow);
        }

        _audio.Stop(ent.Comp.AudioStream);
    }
}
