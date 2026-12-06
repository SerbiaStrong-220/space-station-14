// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Contraband;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
using Robust.Shared.Physics.Collision.Shapes;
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
    }

    private void OnMapInit(Entity<MetalDetectorComponent> ent, ref MapInitEvent args)
    {
        UpdateVisualState(ent.Owner);

        // The gate is a sensor: a non-hard fixture covering the passage reports everyone who walks through it.
        if (!TryComp<PhysicsComponent>(ent, out var body))
            return;

        // The sensor only covers the middle of the passage, so walking past the frame does not trigger it.
        var shape = new PhysShapeCircle(ent.Comp.SensorRadius);

        // Contacts with mobs, items and other movable things; the fixture is non-hard and does not block movement.
        var watched = CollisionGroup.MidImpassable
            | CollisionGroup.HighImpassable
            | CollisionGroup.LowImpassable;

        var created = _fixture.TryCreateFixture(ent.Owner,
            shape,
            MetalDetectorComponent.SensorFixtureId,
            hard: false,
            body: body,
            collisionLayer: (int) watched,
            collisionMask: (int) watched);

        DebugTools.Assert(created, $"Failed to create the sensor fixture on {ToPrettyString(ent.Owner)}");
    }

    private void OnAnchorChanged(Entity<MetalDetectorComponent> ent, ref AnchorStateChangedEvent args)
    {
        // Visitors tracked by contacts are only valid while the gate stays in place.
        ent.Comp.Visitors.Clear();

        if (args.Anchored && TryComp<PhysicsComponent>(ent, out var body))
            _physics.RegenerateContacts((ent.Owner, body));
    }

    private void OnStartCollide(Entity<MetalDetectorComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        var target = args.OtherEntity;

        if (TerminatingOrDeleted(target))
            return;

        var active = _power.IsPowered(ent.Owner) && ent.Comp.SwitchedOn;

        // Contraband thrown through the gate is caught too, but it does not count as a visitor.
        if (!HasComp<MobStateComponent>(target)
            && TryComp<ThrownItemComponent>(target, out var thrown)
            && !thrown.Landed)
        {
            if (active && ScanEntity(target, 0, ent.Comp))
                ReactThrown(ent, target);

            return;
        }

        // Only creatures and things with an inventory are tracked; crates and other containers are ignored.
        if (!HasComp<MobStateComponent>(target) && !HasComp<InventoryComponent>(target))
            return;

        // Ghosts are not scanned.
        if (HasComp<GhostComponent>(target))
            return;

        ent.Comp.Visitors.RemoveWhere(uid => TerminatingOrDeleted(uid));

        // Everything inside is tracked even while the gate is off, so switching it back on re-checks the queue.
        if (!ent.Comp.Visitors.Add(target))
            return;

        if (active)
            React(ent, target);
    }

    /// <summary>
    /// The reaction itself: greeting, alarm or electrocution depending on the mode and the inventory.
    /// </summary>
    private void React(Entity<MetalDetectorComponent> ent, EntityUid target)
    {
        React(ent, target, HasContraband(target, ent.Comp));
    }

    private void React(Entity<MetalDetectorComponent> ent, EntityUid target, bool contraband)
    {
        var now = _timing.CurTime;

        // Secret mode: contraband gets the clear message, otherwise the visitor is electrocuted.
        if (ent.Comp.Mode == MetalDetectorMode.Secret)
        {
            if (contraband)
                Say(ent, Loc.GetString(ent.Comp.ClearMessage));
            else
                Punish(ent, now, target);

            return;
        }

        if (!contraband)
        {
            Say(ent, GetTaunt(target, ent.Comp) ?? GetGreeting(target, ent.Comp));
            return;
        }

        Alarm(ent, now, GetContrabandMessage(target, ent.Comp));
    }

    /// <summary>
    /// Contraband thrown through the gate: the usual alarm, or the clear message in secret mode
    /// so an EMAGed gate does not reveal itself.
    /// </summary>
    private void ReactThrown(Entity<MetalDetectorComponent> ent, EntityUid target)
    {
        if (ent.Comp.Mode == MetalDetectorMode.Secret)
        {
            Say(ent, Loc.GetString(ent.Comp.ClearMessage));
            return;
        }

        var message = Loc.GetString(ent.Comp.ThrownMessage, ("name", Identity.Name(target, EntityManager)));
        Alarm(ent, _timing.CurTime, message);
    }

    /// <summary>
    /// Re-checks everyone who was inside while the gate was switched off or had no power.
    /// Only one reaction is played so switching the gate on does not flood the chat.
    /// </summary>
    private void ReactToVisitors(Entity<MetalDetectorComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner) || !ent.Comp.SwitchedOn)
            return;

        EntityUid? firstClean = null;
        foreach (var visitor in ent.Comp.Visitors)
        {
            if (TerminatingOrDeleted(visitor))
                continue;

            // Contraband is reported first; a clean visitor only speaks if nobody was caught.
            var contraband = HasContraband(visitor, ent.Comp);
            if (contraband)
            {
                React(ent, visitor, contraband: true);
                return;
            }

            firstClean ??= visitor;
        }

        if (firstClean is { } clean)
            React(ent, clean, contraband: false);
    }

    private void OnEndCollide(Entity<MetalDetectorComponent> ent, ref EndCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        ent.Comp.Visitors.Remove(args.OtherEntity);
    }

    /// <summary>
    /// Whether the entity carries contraband anywhere. Internal so integration tests can check the scan directly.
    /// </summary>
    internal bool HasContraband(EntityUid uid, MetalDetectorComponent comp)
    {
        // Inventory slots are containers too, so the recursive scan already covers worn and held items.
        return ScanEntity(uid, 0, comp);
    }

    /// <summary>
    /// Recursively checks the entity and everything in its containers. Installed implants are skipped.
    /// </summary>
    private bool ScanEntity(EntityUid uid, int depth, MetalDetectorComponent comp)
    {
        if (depth > comp.MaxContainerDepth)
            return false;

        var prototypeId = MetaData(uid).EntityPrototype?.ID;

        if (HasComp<ContrabandComponent>(uid))
            return true;

        if (prototypeId != null && comp.Contraband.Contains(prototypeId))
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        // Installed implants are hidden, but the same container on a loaded implanter is not.
        var implanted = HasComp<ImplantedComponent>(uid);

        foreach (var container in manager.Containers.Values)
        {
            if (container.ID == ImplanterComponent.ImplantSlotId && implanted)
                continue;

            foreach (var contained in container.ContainedEntities)
            {
                if (ScanEntity(contained, depth + 1, comp))
                    return true;
            }
        }

        return false;
    }
}
