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

    private bool TryThrowFromExplosion(EntityUid uid, MapCoordinates epicenter, float speed,
        float? mobDistance = null, float maximumMobSpeed = 0f)
    {
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid)
            || !_physicsQuery.TryComp(uid, out var physics))
        {
            return false;
        }

        var isMobThrow = mobDistance.HasValue;
        if (isMobThrow
            ? (physics.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) == 0
            : physics.BodyType != BodyType.Dynamic)
        {
            return false;
        }

        var xform = Transform(uid);
        if (xform.Anchored || xform.MapID != epicenter.MapId)
            return false;

        var direction = _transformSystem.GetWorldPosition(xform) - epicenter.Position;
        if (direction.IsLengthZero())
            direction = _robustRandom.NextVector2().Normalized();

        var previousVelocity = physics.LinearVelocity;
        if (isMobThrow)
        {
            direction = direction.Normalized() * mobDistance!.Value;
            speed = MathF.Max(1f, mobDistance.Value * ExplosionAftermathSystem.ThrowSpeedPerTile);

            // A timed item throw would reset an active jetpack's InAir state when it ends.
            // In weightlessness there is no floor distance to compensate, so use a native impulse instead.
            if (_blastGravity.IsWeightless(uid))
            {
                var delta = LimitBlastVelocity(previousVelocity, direction.Normalized() * speed, maximumMobSpeed);
                if (delta.IsLengthZero())
                    return false;

                _blastPhysics.ApplyLinearImpulse(uid, delta * physics.Mass, body: physics);
                if ((physics.LinearVelocity - previousVelocity).IsLengthZero())
                    return false;

                RaiseKnockback(uid);
                return true;
            }
        }

        _throwingSystem.TryThrow(uid, direction, physics, xform, speed,
            compensateFriction: isMobThrow, recoil: !isMobThrow, playSound: !isMobThrow, doSpin: !isMobThrow);

        if (!HasComp<ThrownItemComponent>(uid))
            return false;

        if (!isMobThrow)
            return true;

        var limited = LimitBlastVelocity(previousVelocity, physics.LinearVelocity - previousVelocity, maximumMobSpeed);
        _blastPhysics.SetLinearVelocity(uid, previousVelocity + limited, body: physics);
        if ((physics.LinearVelocity - previousVelocity).IsLengthZero())
            return false;

        RaiseKnockback(uid);
        return true;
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
