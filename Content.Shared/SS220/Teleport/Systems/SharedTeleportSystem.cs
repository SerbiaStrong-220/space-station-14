// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Ghost;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.SS220.Grab;
using Content.Shared.Weapons.Misc;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.SS220.Teleport.Systems;

/// <summary>
///     Performs teleportation and raises its common lifecycle events.
/// </summary>
public sealed partial class SharedTeleportSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>
    /// Requests an immediate server teleport after checking TeleportUseAttemptEvent.
    /// Returns true only if a provider moved the target. A cancelled attempt stays silent.
    /// </summary>
    public bool TryRequestTeleport(EntityUid teleporter, TeleportRequestEvent request, LocId? failureMessage = null)
    {
        if (_net.IsClient || TerminatingOrDeleted(teleporter) || TerminatingOrDeleted(request.Target))
            return false;

        var attempt = new TeleportUseAttemptEvent(request.Target, request.User);
        RaiseLocalEvent(teleporter, ref attempt);
        if (attempt.Cancelled)
            return false;

        RaiseLocalEvent(teleporter, ref request);
        if (!request.Handled && failureMessage is { } message)
            _popup.PopupEntity(Loc.GetString(message), request.User, request.User);

        return request.Handled;
    }

    /// <summary>
    /// Moves a target and raises teleport events. Set preserveUses when the caller
    /// handles consumption, and unbuckle to release a seated target before moving.
    /// </summary>
    public bool TryTeleport(
        EntityUid teleporter,
        EntityUid target,
        EntityCoordinates destination,
        bool preserveUses = false,
        bool unbuckle = false)
    {
        if (!Exists(teleporter))
            return false;

        if (!Exists(target))
            return false;

        if (TerminatingOrDeleted(target))
            return false;

        if (!destination.IsValid(EntityManager))
            return false;

        var beforeTeleport = new BeforeTeleportEvent(target);
        RaiseLocalEvent(teleporter, ref beforeTeleport);

        StopTeleportRelationships(target);
        if (unbuckle && TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((target, buckle), target);

        _transform.SetCoordinates(target, Transform(target), destination);

        var targetTeleportedEvent = new TargetTeleportedEvent(target) { PreserveUses = preserveUses };
        RaiseLocalEvent(teleporter, ref targetTeleportedEvent);

        var teleportedEvent = new TeleportedEvent(teleporter);
        RaiseLocalEvent(target, ref teleportedEvent);

        return true;
    }

    /// <summary>
    ///     Teleports an entity without raising teleport lifecycle events or applying their associated effects.
    /// </summary>
    public bool TryTeleportGhost(EntityUid target, EntityCoordinates destination)
    {
        if (!TryComp<GhostComponent>(target, out _))
            return false;

        if (TerminatingOrDeleted(target))
            return false;

        if (!destination.IsValid(EntityManager))
            return false;

        StopTeleportRelationships(target);

        _transform.SetCoordinates(target, Transform(target), destination);
        return true;
    }

    private void StopTeleportRelationships(EntityUid target)
    {
        StopPullingRelationships(target);
        StopGrabRelationships(target);
        _joints.RemoveJoint(target, SharedGrapplingGunSystem.GrapplingJoint);
    }

    private void StopPullingRelationships(EntityUid target)
    {
        if (TryComp(target, out PullableComponent? targetPullable))
            _pulling.TryStopPull(target, targetPullable);

        if (!TryComp(target, out PullerComponent? targetPuller))
            return;

        if (targetPuller.Pulling is not { } pulledTarget)
            return;

        if (!TryComp(pulledTarget, out PullableComponent? pulledEntity))
            return;

        _pulling.TryStopPull(pulledTarget, pulledEntity);
    }

    private void StopGrabRelationships(EntityUid target)
    {
        if (TryComp(target, out GrabbableComponent? targetGrabbable))
            _grab.BreakGrab((target, targetGrabbable));

        if (!TryComp(target, out GrabberComponent? targetGrabber))
            return;

        if (targetGrabber.Grabbing is not { } grabbedTarget)
            return;

        if (!TryComp(grabbedTarget, out GrabbableComponent? grabbedEntity))
            return;

        _grab.BreakGrab((grabbedTarget, grabbedEntity));
    }
}
