// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.SS220.ExplosionAftermath;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ExplosionSystem
{
    [Dependency] private SharedGravitySystem _blastGravity = default!;
    [Dependency] private SharedPhysicsSystem _blastPhysics = default!;

    private EntityQuery<MobStateComponent> _blastMobs;

    private void InitializeMobAftermath()
    {
        _blastMobs = GetEntityQuery<MobStateComponent>();
    }

    /// <summary>Returns true if mob effects replace the normal debris throw, even when knockback is blocked.</summary>
    private bool ApplyMobExposure(
        EntityUid uid,
        MapCoordinates epicenter,
        float intensity,
        EntityUid? cause,
        float damageTaken)
    {
        if (!_blastMobs.HasComp(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            return false;

        var exposure = new ExplosionExposureEvent(epicenter, intensity, cause, damageTaken);
        RaiseLocalEvent(uid, ref exposure);
        if (exposure.ThrowDistance is not { } distance)
            return false;

        if (distance > 0f)
            ThrowMobFromExplosion(uid, epicenter, distance, exposure.MaximumThrowSpeed);

        return true;
    }

    private void ThrowMobFromExplosion(EntityUid uid, MapCoordinates epicenter, float distance, float maximumSpeed)
    {
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid)
            || !_physicsQuery.TryComp(uid, out var physics)
            || (physics.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) == 0)
            return;

        var xform = Transform(uid);
        if (xform.Anchored || xform.MapID != epicenter.MapId)
            return;

        var direction = _transformSystem.GetWorldPosition(xform) - epicenter.Position;
        if (direction.IsLengthZero())
            direction = _robustRandom.NextVector2();

        direction = direction.Normalized();
        var speed = MathF.Max(1f, distance * ExplosionAftermathSystem.ThrowSpeedPerTile);
        var previousVelocity = physics.LinearVelocity;

        // A timed throw would reset an active jetpack's InAir state on landing.
        if (_blastGravity.IsWeightless(uid))
        {
            var delta = LimitBlastVelocity(previousVelocity, direction * speed, maximumSpeed);
            if (delta.IsLengthZero())
                return;

            _blastPhysics.ApplyLinearImpulse(uid, delta * physics.Mass, body: physics);
        }
        else
        {
            _throwingSystem.TryThrow(uid, direction * distance, physics, xform, speed,
                compensateFriction: true, recoil: false, playSound: false, doSpin: false);

            if (!HasComp<ThrownItemComponent>(uid))
                return;

            var limited = LimitBlastVelocity(previousVelocity, physics.LinearVelocity - previousVelocity, maximumSpeed);
            _blastPhysics.SetLinearVelocity(uid, previousVelocity + limited, body: physics);
        }

        if (!(physics.LinearVelocity - previousVelocity).IsLengthZero())
            RaiseKnockback(uid);
    }

    private void RaiseKnockback(EntityUid uid)
    {
        var ev = new ExplosionKnockbackEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    private static Vector2 LimitBlastVelocity(Vector2 velocity, Vector2 impulseVelocity, float maximumSpeed)
    {
        var requestedSpeed = impulseVelocity.Length();
        if (requestedSpeed <= 0f)
            return Vector2.Zero;

        var direction = impulseVelocity / requestedSpeed;
        var speedLimit = MathF.Max(maximumSpeed, velocity.Length());
        var projection = Vector2.Dot(velocity, direction);
        var remaining = MathF.Max(0f, speedLimit * speedLimit - velocity.LengthSquared());
        // Solve |velocity + direction * addedSpeed| <= speedLimit, preserving existing momentum.
        var allowedSpeed = MathF.Max(0f, MathF.Sqrt(projection * projection + remaining) - projection);
        return direction * MathF.Min(requestedSpeed, allowedSpeed);
    }
}
