// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.Access.Components;
using Content.Shared.Contraband;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.SS220.MetalDetector;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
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
        DebugTools.Assert(ent.Comp.GreetingCooldown >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.ReactionDuration >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.EmergencyGlowDuration >= TimeSpan.Zero);
        DebugTools.Assert(ent.Comp.NoAccessPopupCooldown >= TimeSpan.Zero);

        UpdateVisualState(ent.Owner);
    }

    private void OnAnchorChanged(Entity<MetalDetectorComponent> ent, ref AnchorStateChangedEvent args)
    {
        // Visitors tracked by contacts are only valid while the gate stays in place.
        ent.Comp.Visitors.Clear();
        ent.Comp.ThrownItems.Clear();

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
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        var target = args.OtherEntity;

        if (TerminatingOrDeleted(target))
            return;

        var active = _power.IsPowered(ent.Owner) && ent.Comp.SwitchedOn;

        // Thrown items are tracked separately so switching the gate on or restoring power re-checks them.
        if (!HasComp<MobStateComponent>(target)
            && TryComp<ThrownItemComponent>(target, out var thrown)
            && !thrown.Landed)
        {
            if (ent.Comp.ThrownItems.Add(target) && active && ScanEntity(target, ent.Comp))
                ReactThrown(ent, target);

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

        if (active)
            React(ent, target);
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
                SayClear(ent);
            else if (TryShock(ent, target))
                ShockFeedback(ent, now, target);

            return;
        }

        if (!contraband)
        {
            // Walking back and forth should not repeat the same greeting or the TTS line.
            if (now < ent.Comp.NextGreeting)
                return;

            ent.Comp.NextGreeting = now + ent.Comp.GreetingCooldown;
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
            SayClear(ent);
            return;
        }

        var message = Loc.GetString(ent.Comp.ThrownMessage, ("name", Identity.Name(target, EntityManager)));
        Alarm(ent, _timing.CurTime, message);
    }

    /// <summary>
    /// Re-checks everyone who was inside while the gate was switched off or had no power,
    /// then the thrown items. Only one reaction is played so switching the gate on does not flood the chat.
    /// </summary>
    private void ReactToVisitors(Entity<MetalDetectorComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner) || !ent.Comp.SwitchedOn)
            return;

        // Contacts can go stale if a fixture was regenerated; drop everything that is no longer at the gate.
        ent.Comp.Visitors.RemoveWhere(uid => TerminatingOrDeleted(uid) || !IsInRange(ent, uid));
        ent.Comp.ThrownItems.RemoveWhere(uid => TerminatingOrDeleted(uid) || !IsInRange(ent, uid));

        if (ent.Comp.Mode == MetalDetectorMode.Secret)
        {
            // Damage can trigger contact changes. Snapshot the occupants before applying it.
            var now = _timing.CurTime;
            EntityUid? firstShocked = null;
            var detected = false;
            foreach (var visitor in ent.Comp.Visitors.ToArray())
            {
                if (TerminatingOrDeleted(visitor))
                    continue;

                if (HasContraband(visitor, ent.Comp))
                    detected = true;
                else if (TryShock(ent, visitor))
                    firstShocked ??= visitor;
            }

            if (firstShocked is { } shocked)
                ShockFeedback(ent, now, shocked);
            else if (detected || ent.Comp.ThrownItems.Any(item => HasContraband(item, ent.Comp)))
                SayClear(ent);

            return;
        }

        EntityUid? firstClean = null;
        foreach (var visitor in ent.Comp.Visitors)
        {
            // Contraband is reported first; a clean visitor only speaks if nobody was caught.
            if (HasContraband(visitor, ent.Comp))
            {
                React(ent, visitor, contraband: true);
                return;
            }

            firstClean ??= visitor;
        }

        foreach (var item in ent.Comp.ThrownItems)
        {
            if (!HasContraband(item, ent.Comp))
                continue;

            ReactThrown(ent, item);
            return;
        }

        if (firstClean is { } clean)
            React(ent, clean, contraband: false);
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

    /// <summary>Whether the entity carries contraband anywhere.</summary>
    private bool HasContraband(EntityUid uid, MetalDetectorComponent comp)
    {
        return ScanEntity(uid, comp);
    }

    private bool ScanEntity(EntityUid uid, MetalDetectorComponent comp)
    {
        if (!_prototypes.TryIndex(comp.Contraband, out var contraband))
            return false;

        // Department gear is allowed by the visitor's own ID card, not by the card of the carried item.
        var card = _idCard.TryFindIdCard(uid, out var found) ? found : (Entity<IdCardComponent>?) null;

        // Inventory slots are containers too, so the recursive scan already covers worn and held items.
        return ScanEntity(uid, 0, comp.MaxContainerDepth, contraband, card);
    }

    /// <summary>
    /// Recursively checks the entity and everything in its containers. Installed implants are skipped.
    /// </summary>
    private bool ScanEntity(EntityUid uid,
        int depth,
        int maxDepth,
        MetalDetectorContrabandPrototype contraband,
        Entity<IdCardComponent>? card)
    {
        if (depth > maxDepth)
            return false;

        var prototypeId = MetaData(uid).EntityPrototype?.ID;

        if (TryComp<ContrabandComponent>(uid, out var contrabandComp)
            && IsReportable(contrabandComp, contraband, card))
            return true;

        if (prototypeId != null && contraband.Items.Contains(prototypeId))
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
                if (ScanEntity(contained, depth + 1, maxDepth, contraband, card))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the gate reports this piece of contraband. Serious severities are always reported;
    /// restricted gear is fine for the department or job its prototype allows.
    /// </summary>
    private bool IsReportable(ContrabandComponent contraband,
        MetalDetectorContrabandPrototype prototype,
        Entity<IdCardComponent>? card)
    {
        if (contraband.Severity.Id == "Restricted")
            return !IsAllowedByCard(contraband, card);

        return prototype.Severities.Contains(contraband.Severity);
    }
}
