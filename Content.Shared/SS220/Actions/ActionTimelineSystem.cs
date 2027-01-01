// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.EntityEffects;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Actions;

public sealed partial class ActionTimelineSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActiveActionTimelineComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ActiveActionTimelineComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ActiveActionTimelineComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ActiveActionTimelineComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<ActiveActionTimelineComponent, ChangeDirectionAttemptEvent>(OnDirection);
    }

    /// <summary>
    /// Starts a server-authoritative timeline after the action request has been validated.
    /// </summary>
    /// <param name="requireOwned">Whether the action must be attached to the performer.</param>
    public bool TryStart(EntityUid performer, Entity<ActionTimelineComponent> timeline, RequestPerformActionEvent request, bool requireOwned = true)
    {
        if (!IsAvailable(performer) || HasComp<ActiveActionTimelineComponent>(performer))
            return false;

        if (!IsAvailable(timeline.Owner) || !TryComp<ActionComponent>(timeline, out var action))
            return false;

        if (!TryGetEntity(request.Action, out var actionId) || actionId != timeline.Owner)
            return false;

        if (!HasValidOwner(performer, action, requireOwned) || !IsAvailable(action.Container ?? performer))
            return false;

        var comp = timeline.Comp;
        if (action.ClientExclusive || !IsValid(comp))
        {
            Log.Error($"Invalid action timeline on {ToPrettyString(timeline)}.");
            return false;
        }

        if (!_net.IsServer)
        {
            return true;
        }

        var transform = Transform(performer);
        if (transform.MapID == MapId.Nullspace || !TryGetTarget(request, transform, out var target))
        {
            return false;
        }

        var active = new ActiveActionTimelineComponent
        {
            Action = timeline,
            Provider = action.Container ?? performer,
            RequireOwned = requireOwned,
            Request = request,
            Map = transform.MapID,
            MovementMultiplier = comp.MovementMultiplier,
            LockFacing = comp.LockFacing,
            StartedAt = _timing.CurTime,
        };
        AddComp(performer, active);
        if (!IsCurrent(performer, active))
        {
            StopCurrent(performer, active);
            return false;
        }

        if (comp.CastRune is { } rune)
        {
            var spawned = SpawnAttachedTo(rune, target ?? new EntityCoordinates(performer, Vector2.Zero));
            if (IsCurrent(performer, active))
            {
                active.CastRune = spawned;
            }
            else
            {
                QueueDel(spawned);
                StopCurrent(performer, active);
                return false;
            }
        }

        return true;
    }

    //SS220-dragon-breath begin
    /// <summary>Whether the performer is still running the specified server-authoritative timeline.</summary>
    public bool IsRunning(EntityUid performer, EntityUid action)
    {
        if (!_net.IsServer || !TryComp<ActiveActionTimelineComponent>(performer, out var active))
            return false;

        return active.Action == action && IsCurrent(performer, active);
    }

    /// <summary>Cancels only the specified active timeline, releasing its movement and facing restrictions.</summary>
    public void Cancel(EntityUid performer, EntityUid action)
    {
        if (_net.IsServer && !TerminatingOrDeleted(performer) &&
            TryComp<ActiveActionTimelineComponent>(performer, out var active) && active.Action == action)
        {
            RemComp(performer, active);
        }
    }

    /// <summary>
    /// Updates facing for an already performed channeled action, without changing its original request
    /// or advancing, replaying or charging the timeline.
    /// </summary>
    public bool TrySetFacingDirection(EntityUid performer, EntityUid action, Vector2 direction)
    {
        if (!IsRunning(performer, action) || !TryComp<ActiveActionTimelineComponent>(performer, out var active))
            return false;

        if (!active.Performed || !active.LockFacing)
            return false;

        if (!TryComp<ActionTimelineComponent>(action, out var timeline) || !timeline.AllowFacingDirectionOverride)
            return false;

        if (!TryComp(performer, out TransformComponent? xform) || xform.MapID != active.Map)
            return false;

        var lengthSquared = direction.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared <= 0.0001f)
        {
            return false;
        }

        active.FacingDirectionOverride = direction / MathF.Sqrt(lengthSquared);
        return true;
    }
    //SS220-dragon-breath end

    private static bool HasValidOwner(EntityUid performer, ActionComponent action, bool requireOwned)
    {
        return action.AttachedEntity == performer || (!requireOwned && action.AttachedEntity == null);
    }

    /// <summary>
    /// Checks timeline duration, frame ordering, motion and execution keyframe invariants.
    /// </summary>
    public static bool IsValid(ActionTimelineComponent timeline)
    {
        if (timeline.Duration <= TimeSpan.Zero || !float.IsFinite(timeline.MovementMultiplier) || timeline.MovementMultiplier < 0)
        {
            return false;
        }

        //SS220-dragon-breath begin
        if (timeline.AllowFacingDirectionOverride && !timeline.LockFacing)
        {
            return false;
        }
        //SS220-dragon-breath end

        var previous = TimeSpan.Zero;
        var performances = 0;
        foreach (var frame in timeline.Frames)
        {
            if (frame.At < previous || frame.At > timeline.Duration)
            {
                return false;
            }

            if (!float.IsFinite(frame.SpriteOffset.X) || !float.IsFinite(frame.SpriteOffset.Y) ||
                frame.SpriteMotionDuration < TimeSpan.Zero || frame.SpriteMotionDuration > timeline.Duration - frame.At)
            {
                return false;
            }

            previous = frame.At;
            if (frame.PerformAction)
            {
                performances++;
            }

            //SS220-dragon-breath begin
            if (timeline.AllowFacingDirectionOverride && frame.TargetEffects.Count > 0)
            {
                return false;
            }
            //SS220-dragon-breath end

            if (performances == 0 && (frame.CasterEffects.Count > 0 || frame.TargetEffects.Count > 0))
            {
                return false;
            }
        }

        return performances == 1;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
        {
            return;
        }

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveActionTimelineComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var active, out var xform))
        {
            if (!TryGetFrameContext(uid, active, xform, out var request, out var timeline))
            {
                StopCurrent(uid, active);
                continue;
            }

            //SS220-dragon-breath begin
            EntityCoordinates? target = null;
            if ((!active.Performed || !timeline.AllowFacingDirectionOverride || active.FacingDirectionOverride == null) &&
                !TryGetTarget(request, xform, out target))
            {
                StopCurrent(uid, active);
                continue;
            }
            //SS220-dragon-breath end

            //SS220-dragon-breath begin
            if (active.LockFacing)
            {
                var direction = active.FacingDirectionOverride;
                if (direction == null && target is { } position)
                {
                    direction = _transform.ToMapCoordinates(position).Position - _transform.GetMapCoordinates(uid, xform: xform).Position;
                }

                if (direction is { } facing)
                {
                    var lengthSquared = facing.LengthSquared();
                    if (!float.IsFinite(lengthSquared))
                    {
                        RemComp(uid, active);
                        continue;
                    }

                    if (lengthSquared > 0.0001f)
                        _transform.SetWorldRotation(xform, facing.ToWorldAngle());
                }
            }
            //SS220-dragon-breath end

            var elapsed = now - active.StartedAt;
            while (active.NextFrame < timeline.Frames.Count && timeline.Frames[active.NextFrame].At <= elapsed)
            {
                var frame = timeline.Frames[active.NextFrame++];
                if (!RunFrame(uid, active, request, frame) || !IsCurrent(uid, active))
                {
                    StopCurrent(uid, active);
                    break;
                }
            }

            if (elapsed >= timeline.Duration || !IsCurrent(uid, active))
                StopCurrent(uid, active);
        }
    }

    private bool IsAvailable(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    }

    private bool HasCurrentComponent(EntityUid performer, ActiveActionTimelineComponent active)
    {
        return !TerminatingOrDeleted(performer) &&
               active.LifeStage == ComponentLifeStage.Running &&
               TryComp<ActiveActionTimelineComponent>(performer, out var current) && ReferenceEquals(active, current);
    }

    private void StopCurrent(EntityUid performer, ActiveActionTimelineComponent active)
    {
        if (HasCurrentComponent(performer, active))
            RemComp(performer, active);
    }

    private bool IsCurrent(EntityUid performer, ActiveActionTimelineComponent active)
    {
        if (!HasCurrentComponent(performer, active) || !IsAvailable(performer))
            return false;

        if (!IsAvailable(active.Action) || !IsAvailable(active.Provider))
            return false;

        if (!TryComp<ActionComponent>(active.Action, out var action) || !HasComp<ActionTimelineComponent>(active.Action))
            return false;

        if (action.ClientExclusive || !HasValidOwner(performer, action, active.RequireOwned))
            return false;

        return (action.Container ?? performer) == active.Provider;
    }

    private bool TryGetFrameContext(EntityUid performer, ActiveActionTimelineComponent active, TransformComponent xform,
        out RequestPerformActionEvent request, out ActionTimelineComponent timeline)
    {
        request = default!;
        timeline = default!;
        if (!IsCurrent(performer, active) || active.Request is not { } currentRequest)
            return false;

        if (!TryComp<ActionTimelineComponent>(active.Action, out var currentTimeline) ||
            !TryComp<ActionComponent>(active.Action, out var action))
            return false;

        if ((!active.Performed && !action.Enabled) || xform.MapID != active.Map)
            return false;

        if (action.CheckConsciousness && !_blocker.CanConsciouslyPerformAction(performer))
            return false;

        if (action.CheckCanInteract && !_blocker.CanInteract(performer, null))
            return false;

        request = currentRequest;
        timeline = currentTimeline;
        return true;
    }

    private bool TryGetTarget(RequestPerformActionEvent request, TransformComponent xform, out EntityCoordinates? target)
    {
        target = null;
        if (request.EntityTarget is { } targetNet)
        {
            if (!TryGetEntity(targetNet, out var entity) || !IsAvailable(entity.Value) ||
                !TryComp(entity.Value, out TransformComponent? entityTransform) || entityTransform.MapID != xform.MapID)
            {
                return false;
            }

            target = new EntityCoordinates(entity.Value, Vector2.Zero);
        }

        if (request.EntityCoordinatesTarget is { } coordinates)
        {
            if (!float.IsFinite(coordinates.X) || !float.IsFinite(coordinates.Y) ||
                !TryGetEntity(coordinates.NetEntity, out var anchor) || !IsAvailable(anchor.Value))
            {
                return false;
            }

            var local = new EntityCoordinates(anchor.Value, coordinates.Position);
            if (!local.IsValid(EntityManager))
            {
                return false;
            }

            target = local;
        }

        if (target == null)
            return true;

        var mapTarget = _transform.ToMapCoordinates(target.Value);
        return mapTarget.MapId == xform.MapID && float.IsFinite(mapTarget.Position.X) && float.IsFinite(mapTarget.Position.Y);
    }

    private bool RunFrame(EntityUid performer, ActiveActionTimelineComponent active, RequestPerformActionEvent request, ActionTimelineFrame frame)
    {
        if (!IsCurrent(performer, active))
            return false;

        if (frame.PerformAction)
        {
            ClearRune(active);
            var ev = new ActionTimelinePerformEvent(performer, request, active.RequireOwned, active.Action, active.Provider);
            RaiseLocalEvent(ref ev);
            if (!ev.Succeeded || !IsCurrent(performer, active))
            {
                return false;
            }

            active.Performed = true;
        }

        if (!IsCurrent(performer, active))
        {
            return false;
        }

        if (frame.Sound != null)
        {
            _audio.PlayPvs(frame.Sound, performer);
        }

        if (frame.Visual is { } visual)
        {
            SpawnAttachedTo(visual, new EntityCoordinates(performer, Vector2.Zero));
            if (!IsCurrent(performer, active))
            {
                return false;
            }
        }

        if (frame.Speech is { } speech)
        {
            RaiseLocalEvent(new ActionTimelineSpeechEvent(performer, speech));
            if (!IsCurrent(performer, active))
            {
                return false;
            }
        }

        if (frame.SpriteMotionDuration > TimeSpan.Zero)
        {
            active.MotionOffset = frame.SpriteOffset;
            active.MotionStartedAt = active.StartedAt + frame.At;
            active.MotionDuration = frame.SpriteMotionDuration;
            Dirty(performer, active);
        }

        foreach (var effect in frame.CasterEffects)
        {
            if (!IsCurrent(performer, active))
            {
                return false;
            }

            _effects.TryApplyEffect(performer, effect, user: performer);
        }

        if (frame.TargetEffects.Count > 0)
        {
            if (!TryGetEntity(request.EntityTarget, out var target))
                return false;

            foreach (var effect in frame.TargetEffects)
            {
                if (!IsCurrent(performer, active))
                    return false;

                // An earlier keyframe or effect may have moved or changed the target.
                // Recheck target eligibility only; do not replay confirmation or spend costs.
                var check = new ActionTimelineTargetCheckEvent(performer, active.Action, target.Value);
                RaiseLocalEvent(ref check);
                if (!check.Valid || !IsCurrent(performer, active))
                    return false;

                _effects.TryApplyEffect(target.Value, effect, user: performer);
            }
        }

        return true;
    }

    private void OnStartup(Entity<ActiveActionTimelineComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnShutdown(Entity<ActiveActionTimelineComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer)
        {
            ClearRune(ent.Comp);
            var ended = new ActionTimelineEndedEvent(ent.Owner, ent.Comp.Action, ent.Comp.Provider);
            RaiseLocalEvent(ref ended);
        }
        else
        {
            // Robust allows only one directed subscription per component/event pair.
            var stopped = new ActionTimelineStoppedEvent(ent.Owner);
            RaiseLocalEvent(ref stopped);
        }

        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void ClearRune(ActiveActionTimelineComponent active)
    {
        if (active.CastRune is not { } rune)
        {
            return;
        }

        active.CastRune = null;
        QueueDel(rune);
    }

    private void OnState(Entity<ActiveActionTimelineComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnSpeed(Entity<ActiveActionTimelineComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage < ComponentLifeStage.Stopping)
        {
            args.ModifySpeed(ent.Comp.MovementMultiplier);
        }
    }

    private void OnDirection(Entity<ActiveActionTimelineComponent> ent, ref ChangeDirectionAttemptEvent args)
    {
        if (ent.Comp.LockFacing && ent.Comp.LifeStage < ComponentLifeStage.Stopping)
        {
            args.Cancel();
        }
    }
}

/// <summary>
/// Raised on the server when an active timeline reaches its execution frame.
/// The action system revalidates the original request, action and provider, and sets Succeeded.
/// </summary>
[ByRefEvent]
public record struct ActionTimelinePerformEvent(EntityUid Performer, RequestPerformActionEvent Request, bool RequireOwned, EntityUid Action, EntityUid Provider, bool Succeeded = false);

/// <summary>Revalidates the entity target for a timeline effect without repeating the action attempt.</summary>
[ByRefEvent]
public record struct ActionTimelineTargetCheckEvent(EntityUid Performer, EntityUid Action, EntityUid Target, bool Valid = false);

/// <summary>
/// Raised once on the server when a timeline ends or is cancelled.
/// Systems that own additional cast effects use this instead of subscribing to the timeline component shutdown.
/// </summary>
[ByRefEvent]
public readonly record struct ActionTimelineEndedEvent(EntityUid Performer, EntityUid Action, EntityUid Provider);

/// <summary>Raised locally on the client when timeline state shuts down, to clear presentation.</summary>
[ByRefEvent]
public readonly record struct ActionTimelineStoppedEvent(EntityUid Performer);

/// <summary>Requests a localized spoken line at a timeline keyframe.</summary>
public sealed class ActionTimelineSpeechEvent(EntityUid performer, LocId speech) : EntityEventArgs
{
    public EntityUid Performer { get; } = performer;
    public LocId Speech { get; } = speech;
}
