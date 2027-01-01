// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.SS220.Grab;
using Content.Shared.Weapons.Misc;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.SS220.Teleport.Systems;

/// <summary>
///     Performs teleportation and raises its common lifecycle events.
/// </summary>
public sealed partial class SharedTeleportSystem : EntitySystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedJointSystem _joints = default!;

    /// <summary>Moves a validated target to the destination selected by the provider.</summary>
    public void Teleport(EntityUid teleporter, EntityUid target, EntityCoordinates destination)
    {
        var beforeTeleport = new BeforeTeleportEvent(target);
        RaiseLocalEvent(teleporter, ref beforeTeleport);

        StopTeleportRelationships(target);
        _transform.SetCoordinates(target, Transform(target), destination);

        var targetTeleportedEvent = new TargetTeleportedEvent(target);
        RaiseLocalEvent(teleporter, ref targetTeleportedEvent);

        var teleportedEvent = new TeleportedEvent(teleporter);
        RaiseLocalEvent(target, ref teleportedEvent);
    }

    /// <summary>Moves an observer without triggering teleporter effects or usage events.</summary>
    public void TeleportGhost(EntityUid target, EntityCoordinates destination)
    {
        StopTeleportRelationships(target);
        _transform.SetCoordinates(target, Transform(target), destination);
    }

    private void StopTeleportRelationships(EntityUid target)
    {
        StopPullingRelationships(target);
        StopGrabRelationships(target);
        _joints.RemoveJoint(target, SharedGrapplingGunSystem.GrapplingJoint);

        if (TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((target, buckle), target);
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
