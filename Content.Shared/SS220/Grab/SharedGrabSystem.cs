// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.Grab;

// Baby steps for a bigger system to come
// This is a system separate from PullingSystem due to their different purposes: PullingSystem is meant just to pull things around and GrabSystem is designed for combat
// Current hacks:
// - The control flow comes from PullingSystem 'cuz of input handling
public abstract partial class SharedGrabSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedVirtualItemSystem _virtualItem = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    protected EntityQuery<GrabbableComponent> _grabbableQuery;
    private EntityQuery<GrabberComponent> _grabberQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;

    // NOTE(Alvyr):
    // for now const if it will be good -> make skill dependent
    private const float PassiveGrabAttackMissChance = 0.5f;

    private static readonly LocId PassiveGrabMissPopup = "entity-missed-in-passive-grab";

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedMouseRotatorSystem));

        SubscribeLocalEvent<GrabberComponent, GrabDoAfterEvent>(OnGrabDoAfter);
        SubscribeLocalEvent<GrabbableComponent, MoveInputEvent>(OnMove);
        SubscribeLocalEvent<GrabbableComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<GrabbableComponent, ThrownEvent>(OnThrown);
        SubscribeLocalEvent<GrabberComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
        SubscribeLocalEvent<GrabbableComponent, ComponentShutdown>(OnGrabbableShutdown);
        SubscribeLocalEvent<GrabberComponent, ComponentShutdown>(OnGrabberShutdown);

        SubscribeLocalEvent<GrabberComponent, EnableMouseRotationAttemptEvent>(OnMouseRotatorAttempt);
        SubscribeLocalEvent<GrabbableComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<GrabbableComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<GrabbableComponent, DownAttemptEvent>(OnDownAttempt);
        SubscribeLocalEvent<GrabbableComponent, AttackAttemptEvent>(OnCanAttack);
        SubscribeLocalEvent<GrabbableComponent, AttemptMeleeUserEvent>(OnAttemptMeleeUserEvent);

        SubscribeLocalEvent<GrabberComponent, AttemptMobTargetCollideEvent>(OnAttemptMobTargetCollide);
        SubscribeLocalEvent<GrabbableComponent, AttemptMobTargetCollideEvent>(OnAttemptMobTargetCollide);

        SubscribeLocalEvent<GrabberComponent, PickupAttemptEvent>(OnGrabberPickupAttempt);
        SubscribeLocalEvent<GrabbableComponent, PickupAttemptEvent>(OnGrabbablePickupAttempt);

        SubscribeLocalEvent<GrabberComponent, VirtualItemDeletedEvent>(OnVirtualItemDeleted);

        SubscribeLocalEvent<GrabberComponent, EntGotInsertedIntoContainerMessage>(OnGrabberContainerInsert);
        SubscribeLocalEvent<GrabbableComponent, EntGotInsertedIntoContainerMessage>(OnGrabbableContainerInsert);

        SubscribeLocalEvent<GrabberComponent, BuckledEvent>(OnGrabberBuckled);
        SubscribeLocalEvent<GrabbableComponent, BuckledEvent>(OnGrabbableBuckled);

        InitializeResistance();

        _grabbableQuery = GetEntityQuery<GrabbableComponent>();
        _grabberQuery = GetEntityQuery<GrabberComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
    }

    #region Events Handling

    private void OnGrabDoAfter(Entity<GrabberComponent> grabber, ref GrabDoAfterEvent ev)
    {
        if (ev.Cancelled)
            return;

        if (ev.Target is not { } grabbable)
            return;

        if (!_grabbableQuery.TryComp(grabbable, out var grabbableComp))
            return;

        _audio.PlayPredicted(grabber.Comp.GrabSound, grabber, grabber);

        if (grabbableComp.GrabStage == GrabStage.None)
        {
            DoInitialGrab((grabber, grabber.Comp), (grabbable, grabbableComp), GrabStage.Passive);
            return;
        }

        UpgradeGrab((grabber, grabber.Comp), (grabbable, grabbableComp));
    }

    private void OnMove(Entity<GrabbableComponent> grabbable, ref MoveInputEvent ev)
    {
        if (!grabbable.Comp.Grabbed)
            return;

        TryBreakGrab((grabbable, grabbable.Comp));
    }

    private void OnThrown(Entity<GrabbableComponent> ent, ref ThrownEvent args)
    {
        if (!ent.Comp.Grabbed)
            return;

        BreakGrab((ent, ent.Comp));
    }

    private void OnRefreshMovementSpeed(Entity<GrabberComponent> grabber, ref RefreshMovementSpeedModifiersEvent ev)
    {
        if (grabber.Comp.Grabbing is not { } grabbing)
            return;

        if (!_grabbableQuery.TryComp(grabbing, out var grabbableComp))
            return;

        if (!grabber.Comp.GrabStagesSpeedModifier.TryGetValue(grabbableComp.GrabStage, out var modifier))
            return;

        ev.ModifySpeed(modifier);
    }

    private void OnMouseRotatorAttempt(Entity<GrabberComponent> grabber, ref EnableMouseRotationAttemptEvent ev)
    {
        if (grabber.Comp.Grabbing != null)
            ev.Cancel();
    }

    private void OnCanMove(Entity<GrabbableComponent> grabbable, ref UpdateCanMoveEvent ev)
    {
        if (IsGrabbed((grabbable, grabbable.Comp)))
            ev.Cancel();
    }

    private void OnInteractionAttempt(Entity<GrabbableComponent> grabbable, ref InteractionAttemptEvent ev)
    {
        if (IsGrabbed((grabbable, grabbable.Comp)))
            ev.Cancelled = true;
    }

    private void OnDownAttempt(Entity<GrabbableComponent> grabbable, ref DownAttemptEvent ev)
    {
        if (IsGrabbed((grabbable, grabbable.Comp)))
            ev.Cancel();
    }

    private void OnCanAttack(Entity<GrabbableComponent> grabbable, ref AttackAttemptEvent ev)
    {
        if (grabbable.Comp.GrabStage > GrabStage.Passive)
            ev.Cancel();
    }

    private void OnAttemptMeleeUserEvent(Entity<GrabbableComponent> grabbable, ref AttemptMeleeUserEvent ev)
    {
        if (ev.Cancelled || grabbable.Comp.GrabStage != GrabStage.Passive)
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, PassiveGrabAttackMissChance, GetNetEntity(grabbable), GetNetEntity(ev.Weapon)))
            return;

        ev.Message = Loc.GetString(PassiveGrabMissPopup);
        ev.Cancelled = true;
    }

    // cuz of mob collisions
    private void OnAttemptMobTargetCollide(Entity<GrabberComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        if (ent.Comp.Grabbing == args.User)
            args.Cancelled = true;
    }

    private void OnAttemptMobTargetCollide(Entity<GrabbableComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        if (ent.Comp.GrabbedBy == args.User)
            args.Cancelled = true;
    }

    private void OnDowned(Entity<GrabbableComponent> grabbable, ref DownedEvent ev)
    {
        if (!IsGrabbed((grabbable, grabbable.Comp)))
            BreakGrab((grabbable, grabbable.Comp));
    }

    private void OnVirtualItemDeleted(Entity<GrabberComponent> grabber, ref VirtualItemDeletedEvent ev)
    {
        if (!_grabbableQuery.TryComp(ev.BlockingEntity, out var grabbable))
            return;

        if (!IsGrabbed((ev.BlockingEntity, grabbable)))
            return;

        BreakGrab((ev.BlockingEntity, grabbable));
    }

    private void OnGrabberPickupAttempt(Entity<GrabberComponent> grabber, ref PickupAttemptEvent ev)
    {
        if (grabber.Comp.Grabbing != null)
            ev.Cancel();
    }

    private void OnGrabbablePickupAttempt(Entity<GrabbableComponent> grabbable, ref PickupAttemptEvent ev)
    {
        if (grabbable.Comp.Grabbed)
            ev.Cancel();
    }

    private void OnGrabbableShutdown(Entity<GrabbableComponent> grabbable, ref ComponentShutdown ev)
    {
        if (grabbable.Comp.GrabbedBy is not { } grabber)
            return;

        _grabberQuery.TryComp(grabber, out var grabberComp);
        BreakGrabRelation((grabber, grabberComp), (grabbable.Owner, grabbable.Comp), showPopup: false);
    }

    private void OnGrabberShutdown(Entity<GrabberComponent> grabber, ref ComponentShutdown ev)
    {
        BreakGrabFromGrabber(grabber);
    }

    private void OnGrabberContainerInsert(Entity<GrabberComponent> grabber, ref EntGotInsertedIntoContainerMessage args)
    {
        if (grabber.Comp.Grabbing is not { } grabbable)
            return;

        if (!_grabbableQuery.TryComp(grabbable, out var grabbableComp))
            return;

        BreakGrab((grabbable, grabbableComp));
    }

    private void OnGrabbableContainerInsert(Entity<GrabbableComponent> grabbable, ref EntGotInsertedIntoContainerMessage args)
    {
        BreakGrab((grabbable, grabbable.Comp));
    }

    private void OnGrabberBuckled(Entity<GrabberComponent> grabber, ref BuckledEvent args)
    {
        if (grabber.Comp.Grabbing is not { } grabbable)
            return;
        if (!_grabbableQuery.TryComp(grabbable, out var grabbableComp))
            return;
        BreakGrab((grabbable, grabbableComp));
    }

    private void OnGrabbableBuckled(Entity<GrabbableComponent> grabbable, ref BuckledEvent args)
    {
        BreakGrab((grabbable, grabbable.Comp));
    }

    #endregion

    #region Public API
    public bool TryDoGrab(Entity<GrabberComponent?> grabber, Entity<GrabbableComponent?> grabbable)
    {
        // checks
        if (!_grabberQuery.Resolve(grabber, ref grabber.Comp))
            return false;

        if (!_grabbableQuery.Resolve(grabbable, ref grabbable.Comp))
            return false;

        if (!CanGrab(grabber, grabbable, checkCanPull: false)) // the control flow comes from pulling system after pull checks
            return false;

        if (grabbable.Comp.GrabStage >= GrabStage.Last)
            return true;

        // popup
        var grabberName = Identity.Name(grabber, EntityManager);
        var grabbableName = Identity.Name(grabbable, EntityManager);

        var msg = grabbable.Comp.GrabStage == GrabStage.None
            ? Loc.GetString(grabber.Comp.NewGrabPopup, ("grabber", grabberName), ("grabbable", grabbableName))
            : Loc.GetString(grabber.Comp.GrabUpgradePopup, ("grabber", grabberName), ("grabbable", grabbableName));

        _popup.PopupPredicted(msg, grabber, grabber);

        // get delay
        var nextStage = grabbable.Comp.GrabStage + 1;
        var delay = GetDelay((grabber.Owner, grabber.Comp), (grabbable.Owner, grabbable.Comp), nextStage);

        // do after
        var args = new DoAfterArgs(EntityManager, user: grabber, delay, new GrabDoAfterEvent(), eventTarget: grabber, target: grabbable)
        {
            BlockDuplicate = true,
            BreakOnDamage = true,
            BreakOnMove = true,
            DistanceThreshold = 2f,
            ArgFlags = DoAfterArgFlags.IgnoreTraitsModification | DoAfterArgFlags.IgnoreExperienceModification,
        };

        return _doAfter.TryStartDoAfter(args);
    }

    public bool CanGrab(Entity<GrabberComponent?> grabber, Entity<GrabbableComponent?> grabbable, bool checkCanPull = true)
    {
        if (!_grabberQuery.Resolve(grabber, ref grabber.Comp, false))
            return false;

        if (!_grabbableQuery.Resolve(grabbable, ref grabbable.Comp, false))
            return false;

        if (grabbable.Comp.GrabbedBy != null && grabbable.Comp.GrabbedBy != grabber)
            return false;

        if (_grabbableQuery.TryComp(grabber, out var grabberGrabbable) && grabberGrabbable.GrabbedBy != null)
            return false;

        if (_grabberQuery.TryComp(grabbable, out var grabbableAsGrabber) && grabbableAsGrabber.Grabbing != null)
            return false;

        if (!_interaction.InRangeAndAccessible(grabber.Owner, grabbable.Owner, grabber.Comp.Range))
            return false;

        if (checkCanPull)
            return _pulling.CanPull(grabber, grabbable, ignoreHands: true);

        return true;
    }

    public void ChangeGrabStage(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable, GrabStage newStage)
    {
        var oldStage = grabbable.Comp.GrabStage;
        grabbable.Comp.GrabStage = newStage;
        Dirty(grabbable);

        RefreshGrabResistance(grabbable);

        var ev = new GrabStageChangeEvent(grabber, grabbable, oldStage, newStage); // all fields are readonly so using for both entities should be ok
        RaiseLocalEvent(grabber, ev);
        RaiseLocalEvent(grabbable, ev);

        _movementSpeed.RefreshMovementSpeedModifiers(grabber);
        _blocker.UpdateCanMove(grabbable);
        UpdateAlerts(grabber, grabbable, newStage);
    }

    public void BreakGrab(Entity<GrabbableComponent?> grabbable)
    {
        if (_timing.ApplyingState || !_grabbableQuery.Resolve(grabbable, ref grabbable.Comp) ||
            grabbable.Comp.GrabbedBy is not { } grabber)
        {
            return;
        }

        _grabberQuery.TryComp(grabber, out var grabberComp);
        BreakGrabRelation((grabber, grabberComp), grabbable, showPopup: true);
    }

    /// <summary>Releases the grab even if the target or its component has already disappeared.</summary>
    protected void BreakGrabFromGrabber(Entity<GrabberComponent> grabber)
    {
        if (grabber.Comp.Grabbing is not { } grabbable)
        {
            SetGrabCorrectionActive(grabber, false);
            return;
        }

        _grabbableQuery.TryComp(grabbable, out var grabbableComp);
        BreakGrabRelation((grabber.Owner, grabber.Comp), (grabbable, grabbableComp), showPopup: false);
    }

    private void BreakGrabRelation(Entity<GrabberComponent?> grabber, Entity<GrabbableComponent?> grabbable, bool showPopup)
    {
        // Do not change a replacement component or a valid, unrelated grab.
        if (grabber.Comp?.Grabbing != grabbable.Owner)
            grabber = (grabber.Owner, null);
        if (grabbable.Comp?.GrabbedBy != grabber.Owner)
            grabbable = (grabbable.Owner, null);

        if (grabber.Comp == null && grabbable.Comp == null)
            return;

        // During client state application keep the authoritative links and stage untouched.
        if (_timing.ApplyingState)
        {
            ClearJoints(grabber, grabbable);
            return;
        }

        var oldStage = grabbable.Comp?.GrabStage ?? GrabStage.None;

        // Clear ownership before removing joints or virtual items and before raising events:
        // their callbacks may try to break the same grab again.
        if (grabber.Comp is { } grabberComp)
        {
            grabberComp.Grabbing = null;
            SetGrabCorrectionActive(grabber, false);
            if (!TerminatingOrDeleted(grabber))
                Dirty(grabber.Owner, grabberComp);
        }

        if (grabbable.Comp is { } grabbableComp)
            grabbableComp.GrabbedBy = null;

        var liveGrabber = grabber.Comp != null && !TerminatingOrDeleted(grabber);
        var liveGrabbable = grabbable.Comp != null && !TerminatingOrDeleted(grabbable);

        ClearJoints(grabber, grabbable);

        if (liveGrabber && liveGrabbable)
        {
            ChangeGrabStage((grabber.Owner, grabber.Comp!), (grabbable.Owner, grabbable.Comp!), GrabStage.None);
        }
        else
        {
            // A shutdown may leave only one participant. Restore that survivor without
            // resolving or broadcasting events to the deleted endpoint.
            var ev = new GrabStageChangeEvent(grabber, grabbable, oldStage, GrabStage.None);
            if (liveGrabber)
            {
                RaiseLocalEvent(grabber, ev);
                _movementSpeed.RefreshMovementSpeedModifiers(grabber);
                UpdateAlertFor(grabber, grabber.Comp!.Alert, GrabStage.None, false);
            }

            if (grabbable.Comp is { } targetComp)
            {
                targetComp.GrabStage = GrabStage.None;
                if (liveGrabbable)
                {
                    Dirty(grabbable.Owner, targetComp);
                    RefreshGrabResistance((grabbable.Owner, targetComp));
                    RaiseLocalEvent(grabbable, ev);
                    _blocker.UpdateCanMove(grabbable);
                    UpdateAlertFor(grabbable, targetComp.Alert, GrabStage.None, true);
                }
            }
        }

        if (!TerminatingOrDeleted(grabbable))
        {
            // TODO SS220 This shouldn't be handled here
            if (liveGrabbable && _mobState.IsIncapacitated(grabbable))
                _standing.Down(grabbable);

            if (showPopup && liveGrabber && liveGrabbable)
                _popup.PopupPredicted(Loc.GetString(grabbable.Comp!.BreakFreePopup, ("grabbable", MetaData(grabbable).EntityName)), grabbable, null);

            _virtualItem.DeleteInHandsMatching(grabbable, grabber);
        }

        if (!TerminatingOrDeleted(grabber))
            _virtualItem.DeleteInHandsMatching(grabber, grabbable);
    }

    public bool IsGrabbed(Entity<GrabbableComponent?> grabbable)
    {
        if (!_grabbableQuery.Resolve(grabbable, ref grabbable.Comp, false))
            return false;

        return grabbable.Comp.GrabStage != GrabStage.None;
    }

    public void DoInitialGrab(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable, GrabStage grabStage)
    {
        if (IsGrabbed((grabbable, grabbable.Comp)))
            return;

        foreach (var hand in _hands.EnumerateHands(grabber.Owner))
            _hands.TryDrop(grabber.Owner, hand);

        var freeHands = _hands.GetEmptyHandCount(grabber.Owner);

        if (freeHands < grabber.Comp.NeededHands)
        {
            _popup.PopupClient(Loc.GetString(grabber.Comp.NoFreeHandsPopup), grabber);
            return;
        }

        // grab confirmed
        RemComp<KnockedDownComponent>(grabbable);
        _standing.Stand(grabbable, force: true);
        for (var i = 0; i < grabber.Comp.NeededHands; i++)
        {
            _virtualItem.TrySpawnVirtualItemInHand(grabbable, grabber, out _);

            if (_virtualItem.TrySpawnVirtualItemInHand(grabber, grabbable, out var virtualItem))
                EnsureComp<UnremoveableComponent>(virtualItem.Value);
        }
        grabber.Comp.Grabbing = grabbable;
        grabbable.Comp.GrabbedBy = grabber;
        SetGrabCorrectionActive(grabber, true);

        PlaceGrabbable(grabber, grabbable);
        // Create the joint
        var jointId = $"grab_joint_{GetNetEntity(grabbable)}";
        grabber.Comp.GrabJointId = jointId;
        grabbable.Comp.GrabJointId = jointId;

        var joint = _joints.CreatePrismaticJoint(grabbable, grabber, id: grabbable.Comp.GrabJointId);
        joint.CollideConnected = false;

        if (_physicsQuery.TryComp(grabbable, out var grabbablePhysics) && _physicsQuery.TryComp(grabber, out var grabberPhysics))
        {
            joint.LocalAnchorA = grabbablePhysics.LocalCenter;
            joint.LocalAnchorB = grabberPhysics.LocalCenter + grabber.Comp.GrabOffset;
        }
        else
        {
            joint.LocalAnchorA = Vector2.Zero;
            joint.LocalAnchorB = grabber.Comp.GrabOffset;
        }

        joint.ReferenceAngle = 0f;
        joint.EnableLimit = true;
        joint.LowerTranslation = 0f;
        joint.UpperTranslation = 0f;

        Dirty(grabbable);
        Dirty(grabber);

        // grab initialized, update statuses
        ChangeGrabStage(grabber, grabbable, grabStage);
    }

    #endregion

    #region Private API
    /// <summary>
    /// Notify the server when a grab starts, ends, or the grabber component shuts down.
    /// The client does not perform continuous position correction.
    /// </summary>
    protected virtual void SetGrabCorrectionActive(EntityUid grabber, bool active) { }

    /// <summary>
    /// Position victim in front of grabber
    /// </summary>
    protected void PlaceGrabbable(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable)
    {

        var grabberXform = Transform(grabber);
        var worldRot = _transform.GetWorldRotation(grabberXform);
        var worldPos = _transform.GetWorldPosition(grabberXform) + worldRot.RotateVec(grabber.Comp.GrabOffset);

        _transform.SetWorldPositionRotation(grabbable, worldPos, worldRot);
    }

    private void UpgradeGrab(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable)
    {
        ChangeGrabStage(grabber, grabbable, grabbable.Comp.GrabStage + 1);
    }

    private void UpdateAlerts(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable, GrabStage stage)
    {
        UpdateAlertFor(grabber, grabber.Comp.Alert, stage, false);
        UpdateAlertFor(grabbable, grabbable.Comp.Alert, stage, true);
    }

    private void UpdateAlertFor(EntityUid uid, ProtoId<AlertPrototype> alert, GrabStage stage, bool showResistanceCooldown)
    {
        if (stage == GrabStage.None && _alerts.IsShowingAlert(uid, alert))
        {
            _alerts.ClearAlert(uid, alert);
        }
        else if (stage != GrabStage.None)
        {
            var severity = (short)stage;
            var cooldown = GetResistanceStartEndTime(uid);
            if (_alerts.IsShowingAlert(uid, alert))
            {
                var (_, cooldownEnd) = cooldown;
                _alerts.UpdateAlert(uid, alert, severity, showResistanceCooldown ? cooldownEnd : null);
            }
            else
                _alerts.ShowAlert(uid, alert, severity, showResistanceCooldown ? cooldown : null);
        }
    }

    private TimeSpan GetDelay(Entity<GrabberComponent> grabber, Entity<GrabbableComponent> grabbable, GrabStage nextStage)
    {
        var delay = grabber.Comp.FallbackGrabDelay;

        if (grabber.Comp.GrabDelays.TryGetValue(nextStage, out var fetchedDelay))
        {
            delay = fetchedDelay;
        }

        var ev = new GrabDelayModifiersEvent(grabber, grabbable, nextStage, delay);
        RaiseLocalEvent(grabber, ev);

        return ev.Delay;
    }

    /// <summary>Clears joint IDs without requiring either endpoint component to still exist.</summary>
    private void ClearJoints(Entity<GrabberComponent?> grabber, Entity<GrabbableComponent?> grabbable)
    {
        var grabberJoint = grabber.Comp?.GrabJointId;
        var grabbableJoint = grabbable.Comp?.GrabJointId;

        if (grabber.Comp is { } grabberComp)
        {
            grabberComp.GrabJointId = null;
            if (!TerminatingOrDeleted(grabber))
                Dirty(grabber.Owner, grabberComp);
        }

        if (grabbable.Comp is { } grabbableComp)
        {
            grabbableComp.GrabJointId = null;
            if (!TerminatingOrDeleted(grabbable))
                Dirty(grabbable.Owner, grabbableComp);
        }

        if (grabberJoint != null)
            _joints.RemoveJoint(grabber, grabberJoint);
        if (grabbableJoint != null)
            _joints.RemoveJoint(grabbable, grabbableJoint);
    }
    #endregion
}
