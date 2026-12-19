// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Destructible;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.PowerCell;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.AirDefense;

public sealed partial class SharedAirDefenseSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedDestructibleSystem _destructible = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private INetManager _net = default!;

    public const string SensorFixture = "airDefense";

    private static readonly EntProtoId EffectEmpPulse = "EffectEmpPulse";

    public override void Initialize()
    {
        SubscribeLocalEvent<AirDefenseComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<AirDefenseComponent, PowerCellChangedEvent>(OnPowerCellChanged);
        SubscribeLocalEvent<AirDefenseComponent, StartCollideEvent>(OnStartCollide);
    }

    private void OnInit(Entity<AirDefenseComponent> ent, ref ComponentInit args)
    {
        ent.Comp.CurrentMissProbability = ent.Comp.DefaultMissProbability;
    }

    private void OnPowerCellChanged(Entity<AirDefenseComponent> ent, ref PowerCellChangedEvent args)
    {
        _appearance.SetData(ent, AirDefenseCellVisuals.HasPowerCell, !args.Ejected);
    }

    private void OnStartCollide(Entity<AirDefenseComponent> ent, ref StartCollideEvent args)
    {
        if (args.OtherFixtureId != ent.Comp.TargetFixtureId)
            return;

        var target = args.OtherEntity;
        if (!HasComp<ProjectileComponent>(target))
            return;

        if (args.OtherFixtureId == SharedProjectileSystem.ProjectileFixture)
        {
            if (_net.IsClient || args.OurFixtureId != SensorFixture)
                return;

            if (!Transform(ent).Anchored)
                return;

            ExecuteDefensiveFire(ent, target, range: 0f);
            return;
        }

        if (!TryComp<FixturesComponent>(ent, out var fixtures) || !TryGetRadius(fixtures, out var radius))
            return;

        ExecuteDefensiveFire(ent, target, radius);
    }

    private static bool TryGetRadius(FixturesComponent fixtures, out float radius)
    {
        radius = 0;
        if (!fixtures.Fixtures.TryGetValue(SensorFixture, out var fixture) || fixture.Shape is not PhysShapeCircle circle)
            return false;

        radius = circle.Radius;
        return true;
    }

    private bool ExecuteDefensiveFire(Entity<AirDefenseComponent> ent, EntityUid target, float range)
    {
        if (!TryComp<GunComponent>(ent, out var gun))
            return false;

        var targetCoords = Transform(target).Coordinates;
        if (!_interaction.InRangeUnobstructed(ent, targetCoords, range, CollisionGroup.Opaque, uid => uid == target))
            return false;

        if (!_whitelist.IsWhitelistPass(ent.Comp.Whitelist, target))
            return false;

        if (!_gun.AttemptShoot(ent, (ent.Owner, gun), targetCoords))
            return false;

        RotateToTarget(ent, target);

        if (_random.Prob(ent.Comp.CurrentMissProbability))
            return false;

        PredictedSpawnAtPosition(EffectEmpPulse, targetCoords);
        _destructible.DestroyEntity(target);
        return true;
    }

    private void RotateToTarget(EntityUid uid, EntityUid target)
    {
        if (!_net.IsServer)
            return;

        var shooterPos = _transform.GetWorldPosition(uid);
        var targetPos = _transform.GetWorldPosition(target);

        var direction = targetPos - shooterPos;
        if (direction.LengthSquared() > 0.001f)
        {
            _transform.SetWorldRotation(uid, direction.ToWorldAngle());
        }
    }
}

[Serializable, NetSerializable]
public enum AirDefenseCellVisuals : byte
{
    HasPowerCell,
}
