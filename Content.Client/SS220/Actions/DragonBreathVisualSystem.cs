// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Interaction;
using Content.Shared.SS220.Actions;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Actions;

/// <summary>
/// Emits a continuous line of native-size flame particles from the dragon's mouth. Visual particles
/// move smoothly every frame and are clipped to solid obstacles independently of server damage pulses.
/// </summary>
public sealed partial class DragonBreathVisualSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;

    private const float MouthOffset = 0.55f;
    private const float WallMargin = 0.3f;
    private const int MaxParticles = 192;
    private const float AimSmoothingRate = 22f;
    private const float MinimumAimChangeSquared = 0.0004f;
    private DragonBreathOverlay _streamOverlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _streamOverlay = new DragonBreathOverlay();
        _overlay.AddOverlay(_streamOverlay);
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<DragonBreathOverlay>();
        _streamOverlay.Dispose();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // A PVS-detached entity is paused and moved to nullspace. Include it here so stale
        // particles cannot reappear when that dragon enters the viewport later.
        var particles = AllEntityQuery<DragonBreathParticlesComponent, TransformComponent>();
        while (particles.MoveNext(out var uid, out var emitter, out var xform))
        {
            if (xform.MapID == MapId.Nullspace)
            {
                RemComp(uid, emitter);
                continue;
            }

            if (IsPaused(uid))
                continue;

            for (var i = emitter.Particles.Count - 1; i >= 0; i--)
            {
                var particle = emitter.Particles[i];
                particle.Age += frameTime;
                if (particle.Map != xform.MapID || particle.Age >= particle.Lifetime)
                {
                    // Order is not significant; avoid shifting all remaining particles.
                    emitter.Particles[i] = emitter.Particles[^1];
                    emitter.Particles.RemoveAt(emitter.Particles.Count - 1);
                    continue;
                }

                particle.Position += particle.Velocity * frameTime;
                emitter.Particles[i] = particle;
            }

            // Already emitted fire dissipates naturally; it never deals damage on the client.
            if (emitter.Particles.Count == 0 && !HasComp<DragonBreathStreamComponent>(uid))
            {
                RemComp(uid, emitter);
            }
        }

        var now = _timing.CurTime;
        var streams = EntityQueryEnumerator<DragonBreathStreamComponent, TransformComponent>();
        while (streams.MoveNext(out var uid, out var stream, out var xform))
        {
            if (now >= stream.EndsAt || xform.MapID == MapId.Nullspace ||
                stream.Direction.LengthSquared() < 0.0001f || stream.ParticleSpeed <= 0 ||
                stream.ParticleInterval <= TimeSpan.Zero || stream.ParticlesPerEmission <= 0)
            {
                continue;
            }

            var emitter = EnsureComp<DragonBreathParticlesComponent>(uid);
            if (emitter.StreamAction != stream.Action || emitter.StreamEndsAt != stream.EndsAt)
            {
                emitter.StreamAction = stream.Action;
                emitter.StreamEndsAt = stream.EndsAt;
                emitter.NextEmission = now;
                emitter.NextAimUpdate = now;
                emitter.LastAimTarget = null;
                emitter.VisualAim = null;
            }

            var origin = _transform.GetMapCoordinates(uid, xform);
            // Local cosmetic aim responds immediately. Other clients use the replicated direction;
            // only the server validates and applies gameplay hits.
            var localAim = _player.LocalEntity == uid ? UpdateAim(stream, emitter, origin, now) : null;
            var targetAim = localAim?.ToAngle() ?? stream.Direction.ToAngle();
            var blend = 1f - MathF.Exp(-AimSmoothingRate * Math.Max(0f, frameTime));
            var visualAim = emitter.VisualAim is { } currentAim
                ? Angle.Lerp(currentAim, targetAim, blend)
                : targetAim;
            emitter.VisualAim = visualAim;

            // At most two waves per frame keep lower-FPS streams dense without unbounded catch-up.
            for (var wave = 0; wave < 2 && emitter.NextEmission <= now; wave++)
            {
                var age = (float) (now - emitter.NextEmission).TotalSeconds;
                Emit(uid, stream, emitter, origin, visualAim, age);
                emitter.NextEmission += stream.ParticleInterval;
            }
            if (emitter.NextEmission <= now)
                emitter.NextEmission = now + stream.ParticleInterval;
        }
    }

    private Vector2? UpdateAim(DragonBreathStreamComponent stream, DragonBreathParticlesComponent emitter,
        MapCoordinates origin, TimeSpan now)
    {
        var screenPosition = _input.MouseScreenPosition;
        if (!screenPosition.IsValid)
            return null;

        var mouse = _eye.PixelToMap(screenPosition);
        var delta = mouse.Position - origin.Position;
        var lengthSquared = delta.LengthSquared();
        if (mouse.MapId != origin.MapId || !float.IsFinite(lengthSquared) || lengthSquared <= 0.0001f)
            return null;

        var direction = delta / MathF.Sqrt(lengthSquared);
        if (now < emitter.NextAimUpdate || stream.Action == NetEntity.Invalid)
            return direction;

        // Aim is only an update to an already active channel, not a new action request.
        emitter.NextAimUpdate = now + DragonBreathAimEvent.UpdateInterval;
        var coordinates = _transform.ToCoordinates(mouse);
        if (!coordinates.IsValid(EntityManager))
            return direction;

        var target = GetNetCoordinates(coordinates);
        if (target.NetEntity == NetEntity.Invalid)
            return direction;

        // Retry unchanged input while a rate-limited authoritative direction has not caught up.
        var aimMatches = Vector2.Dot(direction, stream.Direction) >= 0.999f;
        if (!aimMatches || emitter.LastAimTarget is not { } previous || previous.NetEntity != target.NetEntity ||
            Vector2.DistanceSquared(previous.Position, target.Position) >= MinimumAimChangeSquared)
        {
            emitter.LastAimTarget = target;
            RaiseNetworkEvent(new DragonBreathAimEvent(stream.Action, stream.EndsAt, target));
        }

        return direction;
    }

    private void Emit(EntityUid uid, DragonBreathStreamComponent stream, DragonBreathParticlesComponent emitter,
        MapCoordinates origin, Angle center, float age)
    {
        // All particles follow the same centerline. Vary their phase and speed instead of their
        // direction, so a moving flame stream stays dense without spreading into a cone.
        var direction = center.ToVec();
        var endpoint = new MapCoordinates(origin.Position + direction * stream.Range, origin.MapId);
        var distance = _interaction.UnobstructedDistance(origin, endpoint,
            (int) DragonBreathComponent.ObstructionMask, predicate: entity => entity == uid);
        var travel = distance - MouthOffset - WallMargin;
        if (travel <= 0f)
            return;

        var count = Math.Min(stream.ParticlesPerEmission, 12);
        for (var i = 0; i < count && emitter.Particles.Count < MaxParticles; i++)
        {
            var speed = stream.ParticleSpeed * _random.NextFloat(0.95f, 1.05f);
            // Subdivide the interval into closely spaced flames instead of stacking each wave
            // at a single point. All remain on the same unobstructed centerline.
            var advance = stream.ParticleSpeed * (float) stream.ParticleInterval.TotalSeconds * i / count + speed * age;
            if (advance >= travel)
                break;

            emitter.Particles.Add(new DragonBreathParticle(origin.MapId,
                origin.Position + direction * (MouthOffset + advance), direction * speed,
                center - Angle.FromDegrees(90), 0f, (travel - advance) / speed,
                _random.NextFloat(), i % 2 != 0));
        }
    }
}
