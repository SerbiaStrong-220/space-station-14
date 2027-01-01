// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.Popups;
using Content.Shared.Body.Systems;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Emp;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.SS220.Teleport.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.Server.SS220.UnstableTeleport;

public sealed partial class UnstableTeleporterSystem : EntitySystem
{
    [Dependency] private readonly SharedBloodstreamSystem _blood = default!;
    [Dependency] private readonly SharedChargesSystem _charges = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedTeleportSystem _teleport = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<UnstableTeleporterComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<UnstableTeleporterComponent, EmpPulseEvent>(OnEmp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<UnstableTeleporterComponent, LimitedChargesComponent>();
        while (query.MoveNext(out var uid, out var device, out var charges))
        {
            device.RechargeElapsed += frameTime;
            if (device.RechargeElapsed < 1f)
                continue;

            device.RechargeElapsed -= 1f;
            if (_charges.HasCharges((uid, charges), charges.MaxCharges) || !_random.Prob(device.RechargeChance))
                continue;

            _charges.AddCharges((uid, charges, null), 1);
        }
    }

    private void OnUse(Entity<UnstableTeleporterComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        args.ApplyDelay = false;
        if (_charges.IsEmpty(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("unstable-teleporter-empty"), args.User, args.User);
            return;
        }

        args.ApplyDelay = Jump(ent, args.User);
    }

    private void OnEmp(Entity<UnstableTeleporterComponent> ent, ref EmpPulseEvent args)
    {
        if (!_random.Prob(ent.Comp.EmpChance))
            return;

        args.Affected = true;
        var xform = Transform(ent);
        if (_containers.TryGetOuterContainer(ent, xform, out var container))
        {
            if (HasComp<MobStateComponent>(container.Owner))
                Jump(ent, container.Owner, true);

            return;
        }

        if (_turf.GetTileRef(xform.Coordinates) is not { } tile)
            return;

        var found = false;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(_turf.GetTileCenter(tile), 0.75f))
        {
            var target = Transform(mob);
            if (_containers.TryGetOuterContainer(mob, target, out _)
                || _turf.GetTileRef(target.Coordinates) is not { } other
                || other.GridUid != tile.GridUid || other.GridIndices != tile.GridIndices)
                continue;

            found = true;
            Jump(ent, mob, true);
        }

        if (!found)
            QueueDel(ent);
    }

    private bool Jump(Entity<UnstableTeleporterComponent> ent, EntityUid user, bool emp = false)
    {
        var xform = Transform(user);
        if (_containers.TryGetOuterContainer(user, xform, out _)
            || !TryDestination(ent.Comp, xform, emp, out var destination, out var emergency)
            || !_teleport.TryTeleport(ent, user, destination))
        {
            _popup.PopupEntity(Loc.GetString("unstable-teleporter-failed"), user, user, PopupType.MediumCaution);
            return false;
        }

        _charges.TryUseCharge(ent.Owner);
        _blood.TryBleedOut(user, ent.Comp.BloodLoss);

        if (emergency)
            _popup.PopupEntity(Loc.GetString("unstable-teleporter-emergency"), user, user);

        return true;
    }

    private bool TryDestination(UnstableTeleporterComponent device, TransformComponent xform, bool emp,
        out EntityCoordinates destination, out bool emergency)
    {
        emergency = false;
        var forward = xform.LocalRotation.ToWorldVec();
        var distance = _random.Next(device.MinDistance, device.MaxDistance + 1);
        var target = xform.Coordinates.Offset(forward * distance);
        if (TryLanding(target, out destination))
            return true;

        // EMP disables the emergency sideways correction.
        if (emp)
            return false;

        emergency = true;
        var side = new Vector2(-forward.Y, forward.X) * (_random.Prob(0.5f) ? 1 : -1);
        for (var i = 1; i <= device.EmergencyRange; i++)
        {
            if (TryLanding(target.Offset(side * i), out destination)
                || TryLanding(target.Offset(-side * i), out destination))
                return true;
        }

        return false;
    }

    private bool TryLanding(EntityCoordinates target, out EntityCoordinates destination)
    {
        destination = default;
        if (_turf.GetTileRef(target) is { } tile)
        {
            if (_turf.IsTileBlocked(tile, CollisionGroup.MobMask))
                return false;

            if (!_turf.IsSpace(tile))
            {
                destination = _turf.GetTileCenter(tile);
                return true;
            }
        }

        // Open space must be parented to the map, even when leaving a moving grid.
        var position = _transform.ToMapCoordinates(target);
        if (position.MapId == MapId.Nullspace)
            return false;

        var bounds = Box2.CenteredAround(position.Position, new Vector2(0.7f));
        foreach (var body in _physics.GetCollidingEntities(position.MapId, bounds))
        {
            if (body.CanCollide && body.Hard && (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return false;
        }

        destination = _transform.ToCoordinates(position);
        return true;
    }
}
