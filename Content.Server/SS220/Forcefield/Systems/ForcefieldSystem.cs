// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Server.SS220.Pvs;
using Content.Shared.Damage;
using Content.Shared.SS220.Forcefield.Components;
using Content.Shared.SS220.Forcefield.Systems;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Map;
using Robust.Shared.Enums;
using System.Numerics;
using Content.Shared.Damage.Systems;

namespace Content.Server.SS220.Forcefield.Systems;

public sealed partial class ForcefieldSystem : SharedForcefieldSystem
{
    [Dependency] private FixtureSystem _fixture = default!;
    [Dependency] private PhysicsSystem _physics = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private NavigationPvsOverrideSystem _pvs = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;

    private readonly List<(ICommonSession Session, MapCoordinates Position)> _playerPositions = [];
    private readonly HashSet<SessionPvsEntry> _desiredOverrides = [];
    private float _pvsRange;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, CVars.NetMaxUpdateRange, value => _pvsRange = value, true);

        SubscribeLocalEvent<ForcefieldComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ForcefieldComponent, DamageChangedEvent>(OnDamageChange);
        SubscribeLocalEvent<ForcefieldComponent, MoveEvent>(OnMove);
    }

    public override void Shutdown()
    {
        _playerPositions.Clear();
        _desiredOverrides.Clear();
        _pvs.UpdateForcefieldOverrides(_desiredOverrides);
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _desiredOverrides.Clear();
        var query = EntityQueryEnumerator<ForcefieldComponent, TransformComponent>();
        if (!query.MoveNext(out var uid, out var comp, out var xform))
        {
            _pvs.UpdateForcefieldOverrides(_desiredOverrides);
            return;
        }

        // Resolve each attached player's world position once, rather than once per field.
        _playerPositions.Clear();
        foreach (var session in _player.Sessions)
        {
            if (session.Status == SessionStatus.Disconnected || session.AttachedEntity is not { } attached ||
                !TryComp(attached, out TransformComponent? playerXform) || playerXform.MapID == MapId.Nullspace)
            {
                continue;
            }

            _playerPositions.Add((session, _transform.GetMapCoordinates(attached, xform: playerXform)));
        }

        do
        {
            if (NeedsFigureRefresh(comp, xform.LocalRotation))
                RefreshFigure((uid, comp));

            CollectPvsOverrides((uid, comp), xform);
        } while (query.MoveNext(out uid, out comp, out xform));

        _pvs.UpdateForcefieldOverrides(_desiredOverrides);
        _playerPositions.Clear();
    }

    private void OnMapInit(Entity<ForcefieldComponent> entity, ref MapInitEvent args)
    {
        RefreshFigure(entity);
    }

    private void OnDamageChange(Entity<ForcefieldComponent> entity, ref DamageChangedEvent args)
    {
        if (entity.Comp.FieldOwner is { } owner)
        {
            var ev = new ForcefieldDamageChangedEvent(entity, args);
            RaiseLocalEvent(GetEntity(owner), ev);
        }
    }

    private void OnMove(Entity<ForcefieldComponent> entity, ref MoveEvent args)
    {
        // Physics already updates fixture proxies on translation and reparenting. The shape's
        // local geometry only depends on its parameters and the local rotation.
        if (!NeedsFigureRefresh(entity.Comp, args.NewRotation))
            return;

        RefreshFigure(entity);
    }

    private static bool NeedsFigureRefresh(ForcefieldComponent comp, Angle rotation)
    {
        var parameters = comp.Params;
        if (parameters.Shape.Dirty || !ReferenceEquals(comp.AppliedShape, parameters.Shape))
            return true;

        if (parameters.Shape.OwnerRotation != rotation)
            return true;

        if (!comp.AppliedDensity.Equals(parameters.Density))
            return true;

        if (comp.AppliedCollisionLayer != parameters.CollisionLayer)
            return true;

        return comp.AppliedCollisionMask != parameters.CollisionMask;
    }

    public void RefreshFigure(Entity<ForcefieldComponent> entity)
    {
        if (TerminatingOrDeleted(entity))
            return;

        entity.Comp.Params.Shape.OwnerRotation = Transform(entity).LocalRotation;
        entity.Comp.Params.Shape.Refresh();
        Dirty(entity);

        if (TryComp<FixturesComponent>(entity, out var fixtures))
            RefreshFixtures((entity, entity.Comp, fixtures));

        entity.Comp.AppliedShape = entity.Comp.Params.Shape;
        entity.Comp.AppliedDensity = entity.Comp.Params.Density;
        entity.Comp.AppliedCollisionLayer = entity.Comp.Params.CollisionLayer;
        entity.Comp.AppliedCollisionMask = entity.Comp.Params.CollisionMask;
    }

    public void RefreshFixtures(Entity<ForcefieldComponent?, FixturesComponent?> entity)
    {
        if (TerminatingOrDeleted(entity))
            return;

        if (!Resolve(entity, ref entity.Comp1) ||
            !Resolve(entity, ref entity.Comp2))
            return;

        var forcefield = entity.Comp1;
        var fixtures = entity.Comp2;

        foreach (var fixture in fixtures.Fixtures)
            _fixture.DestroyFixture(entity, fixture.Key, false, manager: fixtures);

        var shapes = forcefield.Params.Shape.GetPhysShapes();
        var density = forcefield.Params.Density / shapes.Count;
        for (var i = 0; i < shapes.Count; i++)
        {
            var shape = shapes[i];
            _fixture.TryCreateFixture(
            entity,
            shape,
            $"shape{i}",
            density: density,
            collisionLayer: forcefield.Params.CollisionLayer,
            collisionMask: forcefield.Params.CollisionMask,
            manager: fixtures,
            updates: false
            );
        }

        _physics.SetCanCollide(entity, true);
        _fixture.FixtureUpdate(entity, manager: fixtures);
    }

    private void CollectPvsOverrides(Entity<ForcefieldComponent> entity, TransformComponent xform)
    {
        if (xform.MapID == MapId.Nullspace || _playerPositions.Count == 0)
            return;

        var invWorldMatrix = _transform.GetInvWorldMatrix(entity);
        foreach (var (session, position) in _playerPositions)
        {
            if (position.MapId != xform.MapID)
                continue;

            var localPosition = Vector2.Transform(position.Position, invWorldMatrix);
            if (entity.Comp.Params.Shape.InRange(localPosition, _pvsRange))
                _desiredOverrides.Add(new SessionPvsEntry(entity.Owner, session));
        }
    }
}

public sealed class ForcefieldDamageChangedEvent(Entity<ForcefieldComponent> forcefield, DamageChangedEvent ev) : EntityEventArgs
{
    public Entity<ForcefieldComponent> Forcefield = forcefield;
    public DamageChangedEvent Event = ev;
}
