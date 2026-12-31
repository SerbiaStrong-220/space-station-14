// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Access.Components;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Contraband;
using Content.Shared.Ghost;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Utility;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Sensor fixture of the gate and the contraband scan of everything that walks or flies through it.
/// </summary>
public sealed partial class MetalDetectorSystem
{
    private void InitializeScanning()
    {
        SubscribeLocalEvent<MetalDetectorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MetalDetectorComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<MetalDetectorComponent, StartCollideEvent>(OnStartCollide);
        SubscribeLocalEvent<MetalDetectorComponent, EndCollideEvent>(OnEndCollide);
        SubscribeLocalEvent<MetalDetectorComponent, ComponentShutdown>(OnComponentShutdown);
    }

    private void OnMapInit(Entity<MetalDetectorComponent> ent, ref MapInitEvent args)
    {
        DebugTools.Assert(ent.Comp.MaxContainerDepth >= 0);
        DebugTools.Assert(ent.Comp.MaxVisitorDistance >= 0f);
        DebugTools.Assert(ent.Comp.FeedbackCooldown >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.EmagDuration >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.ReactionDuration >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.EmergencyGlowDuration >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.NoAccessPopupCooldown >= TimeSpan.Zero);

        if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            ent.Comp.PoweredLoad = receiver.Load;

        UpdateOperation(ent);
    }

    private void OnAnchorChanged(Entity<MetalDetectorComponent> ent, ref AnchorStateChangedEvent args)
    {
        // Visitors tracked by contacts are only valid while the gate stays in place.
        ent.Comp.Visitors.Clear();
        ent.Comp.ThrownItems.Clear();

        if (MetaData(ent).EntityLifeStage < EntityLifeStage.MapInitialized || TerminatingOrDeleted(ent))
            return;

        UpdateOperation(ent);
        if (args.Anchored && TryComp<PhysicsComponent>(ent, out var body))
            _physics.RegenerateContacts((ent.Owner, body));
    }

    private void OnComponentShutdown(Entity<MetalDetectorComponent> ent, ref ComponentShutdown args)
    {
        // Do not keep invalid entity ids in the component after the gate is deleted.
        ent.Comp.Visitors.Clear();
        ent.Comp.ThrownItems.Clear();
    }

    private void OnStartCollide(Entity<MetalDetectorComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId || !Transform(ent).Anchored)
            return;

        var target = args.OtherEntity;

        if (TerminatingOrDeleted(target))
            return;

        var active = CanScan(ent);

        // Thrown items are tracked separately so switching the gate on or restoring power re-checks them.
        if (!HasComp<MobStateComponent>(target)
            && TryComp<ThrownItemComponent>(target, out var thrown)
            && !thrown.Landed)
        {
            if (ent.Comp.ThrownItems.Add(target) && active && HasContraband(target, ent.Comp))
                Alarm(ent);

            return;
        }

        // Only creatures and things with an inventory are tracked. Crates, mechs and other sealed containers
        // are deliberately ignored: their contents are checked only when a visitor carries them through.
        if (!HasComp<MobStateComponent>(target) && !HasComp<InventoryComponent>(target))
            return;

        // Ghosts are not scanned.
        if (HasComp<GhostComponent>(target))
            return;

        ent.Comp.Visitors.RemoveWhere(uid => TerminatingOrDeleted(uid));
        ent.Comp.ThrownItems.RemoveWhere(uid => TerminatingOrDeleted(uid));

        // Everything inside is tracked even while the gate is off, so switching it back on re-checks the queue.
        if (!ent.Comp.Visitors.Add(target))
            return;

        if (active && HasContraband(target, ent.Comp))
            Alarm(ent);
    }

    private void OnEndCollide(Entity<MetalDetectorComponent> ent, ref EndCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        // A multi-fixture entity can still touch the sensor with another fixture.
        if (StillInSensor(ent, args.OtherEntity))
            return;

        ent.Comp.Visitors.Remove(args.OtherEntity);
        ent.Comp.ThrownItems.Remove(args.OtherEntity);
    }

    /// <summary>
    /// Whether any still-touching sensor fixture keeps the entity inside. The ending contact itself is skipped.
    /// </summary>
    private bool StillInSensor(Entity<MetalDetectorComponent> ent, EntityUid target)
    {
        if (!TryComp<FixturesComponent>(ent, out var fixtures))
            return false;

        var contacts = _physics.GetContacts((ent.Owner, fixtures), includeDeleting: true);
        while (contacts.MoveNext(out var contact))
        {
            if (contact is null)
                continue;

            var onSensor = contact.EntityA == ent.Owner && contact.FixtureAId == MetalDetectorComponent.SensorFixtureId
                || contact.EntityB == ent.Owner && contact.FixtureBId == MetalDetectorComponent.SensorFixtureId;

            if (!onSensor)
                continue;

            var other = contact.EntityA == ent.Owner ? contact.EntityB : contact.EntityA;
            if (other != target)
                continue;

            if (contact.IsTouching && !contact.Deleting)
                return true;
        }

        return false;
    }

    private bool CanScan(Entity<MetalDetectorComponent> ent)
    {
        return ent.Comp.SwitchedOn && Transform(ent).Anchored
            && ent.Comp.DisabledUntil == null && _power.IsPowered(ent.Owner);
    }

    private void ReactToVisitors(Entity<MetalDetectorComponent> ent)
    {
        if (!CanScan(ent))
            return;

        ent.Comp.Visitors.RemoveWhere(uid => TerminatingOrDeleted(uid) || !IsInRange(ent, uid));
        ent.Comp.ThrownItems.RemoveWhere(uid => TerminatingOrDeleted(uid) || !IsInRange(ent, uid));

        // One signal covers the whole group. Only the signal is rate-limited.
        foreach (var visitor in ent.Comp.Visitors)
        {
            if (HasContraband(visitor, ent.Comp))
            {
                Alarm(ent);
                return;
            }
        }

        foreach (var item in ent.Comp.ThrownItems)
        {
            if (HasContraband(item, ent.Comp))
            {
                Alarm(ent);
                return;
            }
        }
    }

    private bool IsInRange(Entity<MetalDetectorComponent> ent, EntityUid target)
    {
        if (!TryComp(ent.Owner, out TransformComponent? gateXform)
            || !TryComp(target, out TransformComponent? targetXform)
            || gateXform.MapID != targetXform.MapID)
            return false;

        return gateXform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var distance)
            && distance <= ent.Comp.MaxVisitorDistance;
    }

    private bool HasContraband(EntityUid uid, MetalDetectorComponent comp)
    {
        var card = _idCard.TryFindIdCard(uid, out var found) ? found : (Entity<IdCardComponent>?) null;
        return ScanContents(uid, comp.MaxContainerDepth, card);
    }

    private bool ScanContents(EntityUid uid, int remainingDepth, Entity<IdCardComponent>? card)
    {
        if (TryComp<ContrabandComponent>(uid, out var item) && item.Enabled
            && item.Severity.Id != "Minor" && !IsAllowedByCard(item, card))
            return true;

        if (remainingDepth <= 0 || !TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        var implanted = HasComp<ImplantedComponent>(uid);
        foreach (var container in manager.Containers.Values)
        {
            if (implanted && container.ID == ImplanterComponent.ImplantSlotId)
                continue;

            foreach (var child in container.ContainedEntities)
            {
                if (ScanContents(child, remainingDepth - 1, card))
                    return true;
            }
        }

        return false;
    }

    private bool IsAllowedByCard(ContrabandComponent item, Entity<IdCardComponent>? card)
    {
        if (card is not { } id)
            return false;

        var departments = item.AllowedDepartments;
        var jobs = item.AllowedJobs;
        foreach (var department in id.Comp.JobDepartments)
        {
            if (departments.Contains(department))
                return true;
        }

        if (jobs.Count == 0)
            return false;

        var job = id.Comp.JobPrototype;
        if (job == null && TryComp<PresetIdCardComponent>(id.Owner, out var preset))
            job = preset.JobName;

        if (job is { } known)
            return jobs.Contains(known);

        var title = id.Comp.LocalizedJobTitle;
        if (string.IsNullOrWhiteSpace(title))
            return false;

        foreach (var allowed in jobs)
        {
            if (_prototypes.TryIndex(allowed, out var proto)
                && string.Equals(proto.LocalizedName, title, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
