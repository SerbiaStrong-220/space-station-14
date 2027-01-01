using Content.Shared.SS220.Forcefield.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.SS220.Forcefield.Systems;

public abstract partial class SharedForcefieldSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ForcefieldComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<ForcefieldComponent, AttemptHitscanRaycastHitEvent>(OnHitscanAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<PassForcefieldsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var countBefore = comp.PassedForcefields.Count;
            var ourAABB = _physics.GetWorldAABB(uid);

            // Work backwards to remove stale entries in place without allocating a temporary list.
            for (var i = countBefore - 1; i >= 0; i--)
            {
                var forcefieldUid = GetEntity(comp.PassedForcefields[i]);
                if (!HasComp<ForcefieldComponent>(forcefieldUid) ||
                    !ourAABB.Intersects(_physics.GetWorldAABB(forcefieldUid)))
                {
                    comp.PassedForcefields.RemoveAt(i);
                }
            }

            if (comp.PassedForcefields.Count == 0)
                RemComp<PassForcefieldsComponent>(uid);
            else if (comp.PassedForcefields.Count != countBefore)
                Dirty(uid, comp);
        }
    }

    private void OnPreventCollide(Entity<ForcefieldComponent> entity, ref PreventCollideEvent args)
    {
        var otherUid = args.OtherEntity;
        var netEnt = GetNetEntity(entity);

        if (TryComp<PassForcefieldsComponent>(otherUid, out var passComp) &&
            passComp.PassedForcefields.Contains(netEnt))
        {
            args.Cancelled = true;
            return;
        }

        if (!ShouldCollide(entity, otherUid))
        {
            args.Cancelled = true;

            passComp ??= AddComp<PassForcefieldsComponent>(otherUid);
            passComp.PassedForcefields.Add(netEnt);
            Dirty(otherUid, passComp);
        }
    }

    private void OnHitscanAttempt(Entity<ForcefieldComponent> entity, ref AttemptHitscanRaycastHitEvent args)
    {
        if (!ShouldCollide(entity, args.HitScanEntity))
            args.Cancelled = true;
    }

    public bool ShouldCollide(Entity<ForcefieldComponent> entity, EntityUid uid)
    {
        if (IsInside(entity, uid))
        {
            if ((entity.Comp.Params.CollisionOption & ForcefieldCollisionOptions.InsideGoing) == 0)
                return false;
        }
        else
        {
            if ((entity.Comp.Params.CollisionOption & ForcefieldCollisionOptions.OutsideGoing) == 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Is the entity inside the shape
    /// </summary>
    public bool IsInside(Entity<ForcefieldComponent> entity, EntityUid uid)
    {
        return IsInside(entity, _transform.GetMapCoordinates(uid));
    }

    /// <summary>
    /// Is the world point inside the shape
    /// </summary>
    public bool IsInside(Entity<ForcefieldComponent> entity, MapCoordinates worldPos)
    {
        var forcefieldMap = _transform.GetMapCoordinates(entity).MapId;
        if (forcefieldMap != worldPos.MapId)
            return false;

        var localCoords = _transform.ToCoordinates(entity.Owner, worldPos);
        return entity.Comp.Params.Shape.IsInside(localCoords.Position);
    }
}
