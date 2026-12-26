// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.SS220.Audio;
using Robust.Client.Audio;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Audio;

/// <summary>
/// Adds material-dependent occlusion to positional audio, including every local TTS provider.
/// Global audio and sources with NoOcclusion keep the engine's usual behaviour.
/// </summary>
public sealed partial class SoundOcclusionSystem : EntitySystem
{
    [Dependency] private SharedSoundOcclusionSystem _occlusionExemptions = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IMapManager _mapManager = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private EntityQuery<BroadphaseComponent> _broadphaseQuery;
    private EntityQuery<SoundOcclusionComponent> _occlusionQuery;
    private float _maxRayLength;

    public override void Initialize()
    {
        base.Initialize();

        _broadphaseQuery = GetEntityQuery<BroadphaseComponent>();
        _occlusionQuery = GetEntityQuery<SoundOcclusionComponent>();
        Subs.CVar(_configuration, CVars.AudioRaycastLength, value => _maxRayLength = value, true);
        InitializePropagation();
        InitializeEnvironment();
        _audio.GetOcclusionOverride += GetOcclusion;
    }

    public override void Shutdown()
    {
        _audio.GetOcclusionOverride -= GetOcclusion;
        ShutdownGeometryInvalidation();
        base.Shutdown();
    }

    private float TraceOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignoredEntity)
    {
        if (distance <= 0.1f || _maxRayLength <= 0f || !_map.TryGetMap(listener.MapId, out var map))
            return 0f;

        var length = MathF.Min(distance, _maxRayLength);
        var ray = new CollisionRay(listener.Position, delta / distance, _audio.OcclusionCollisionMask);
        var end = ray.Position + ray.Direction * length;
        var bounds = new Box2(Vector2.Min(ray.Position, end), Vector2.Max(ray.Position, end));
        var state = (System: this, Ray: ray, Length: length, IgnoredEntity: ignoredEntity, Occlusion: 0f);

        // Map broadphases also contain entities outside grids, e.g. in space.
        AccumulateBroadphase(map.Value, ref state);
        _mapManager.FindGridsIntersecting(listener.MapId, bounds, ref state,
            static (EntityUid uid, MapGridComponent _,
                ref (SoundOcclusionSystem System, CollisionRay Ray, float Length, EntityUid? IgnoredEntity, float Occlusion) state) =>
            {
                state.System.AccumulateBroadphase(uid, ref state);
                return true;
            }, approx: true, includeMap: false);

        return state.Occlusion;
    }

    private void AccumulateBroadphase(EntityUid uid,
        ref (SoundOcclusionSystem System, CollisionRay Ray, float Length, EntityUid? IgnoredEntity, float Occlusion) state)
    {
        if (_occlusionExemptions.IsIgnored(uid) || !_broadphaseQuery.TryComp(uid, out var broadphase))
            return;

        var (_, rotation, inverseMatrix) = _transform.GetWorldPositionRotationInvMatrix(uid);
        var ray = new CollisionRay(Vector2.Transform(state.Ray.Position, inverseMatrix),
            new Angle(-rotation.Theta).RotateVec(state.Ray.Direction), state.Ray.CollisionMask);
        var localState = (Query: _occlusionQuery, Exemptions: _occlusionExemptions, Ray: ray, state.Length, state.IgnoredEntity, Occlusion: 0f);

        // Keep all per-ray state on the stack: audio streams can be processed in parallel.
        broadphase.StaticTree.QueryRay(ref localState, AccumulateFixture, ray);
        broadphase.DynamicTree.QueryRay(ref localState, AccumulateFixture, ray);
        state.Occlusion += localState.Occlusion;
    }

    private static bool AccumulateFixture(
        ref (EntityQuery<SoundOcclusionComponent> Query, SharedSoundOcclusionSystem Exemptions, CollisionRay Ray, float Length, EntityUid? IgnoredEntity, float Occlusion) state,
        in FixtureProxy proxy, in Vector2 point, float distance)
    {
        if (distance > state.Length || proxy.Entity == state.IgnoredEntity || state.Exemptions.IsIgnored(proxy.Entity) || !proxy.Fixture.Hard || !proxy.Body.CanCollide)
            return true;

        // Acoustic barriers are explicit: airlocks and windoors need not use the wall collision layer.
        // Untagged colliders retain the engine's original mask and occlusion coefficient.
        var occlusionPerMeter = 1f;
        if (state.Query.TryComp(proxy.Entity, out var material))
            occlusionPerMeter = material.OcclusionPerMeter;
        else if ((proxy.Fixture.CollisionLayer & state.Ray.CollisionMask) == 0)
            return true;

        // Match the engine's broadphase-AABB thickness calculation, but clip it to the sound segment.
        var reverse = new Ray(point + state.Ray.Direction * proxy.AABB.Size.Length() * 2f, -state.Ray.Direction);
        if (!reverse.Intersects(proxy.AABB, out _, out var exit))
            return true;

        var entryDistance = MathF.Max(0f, Vector2.Dot(point - state.Ray.Position, state.Ray.Direction));
        var exitDistance = MathF.Min(state.Length, Vector2.Dot(exit - state.Ray.Position, state.Ray.Direction));
        var thickness = MathF.Max(0f, exitDistance - entryDistance);
        DebugTools.Assert(float.IsFinite(occlusionPerMeter) && occlusionPerMeter >= 0f);
        state.Occlusion += thickness * occlusionPerMeter;
        return true;
    }
}
