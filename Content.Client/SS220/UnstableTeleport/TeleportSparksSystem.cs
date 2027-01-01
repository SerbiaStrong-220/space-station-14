// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Physics;
using Robust.Client.Graphics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Client.SS220.UnstableTeleport;

public sealed partial class TeleportSparksSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly RayCastSystem _rays = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private const int MaxBounces = 3;

    private static readonly Vector2[] SparkPaths = CreateSparkPaths();

    // Every burst starts with the same pattern. Only collisions change the paths.
    private static Vector2[] CreateSparkPaths()
    {
        const int count = 64;
        var random = new System.Random(220);
        var paths = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var angle = (i + random.NextSingle()) * MathF.Tau / count;
            paths[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (1.25f + random.NextSingle() * 1.2f);
        }

        return paths;
    }

    private TeleportSparksOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new TeleportSparksOverlay();
        _overlays.AddOverlay(_overlay);
        SubscribeLocalEvent<TeleportSparksVisualsComponent, ComponentStartup>(OnStartup);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);

        base.Shutdown();
    }

    private void OnStartup(Entity<TeleportSparksVisualsComponent> ent, ref ComponentStartup args)
    {
        var xform = Transform(ent);
        if (xform.MapUid == null || !TryComp<TimedDespawnComponent>(ent, out var despawn))
            return;

        var sparks = ent.Comp;
        sparks.StartTime = _timing.CurTime;
        sparks.Duration = despawn.Lifetime;
        sparks.Segments.Clear();

        var origin = _transform.GetWorldPosition(xform);
        var filter = new QueryFilter { MaskBits = (long) (CollisionGroup.Impassable | CollisionGroup.HighImpassable) };

        // Trace once per burst. Each segment uses a fraction of the original flight time.
        foreach (var path in SparkPaths)
        {
            var travel = path;
            var from = origin;
            var start = 0f;
            for (var bounce = 0; bounce <= MaxBounces && start < 1f; bounce++)
            {
                var ray = _rays.CastRayClosest(xform.MapID, from, travel, filter);
                if (!ray.Hit)
                {
                    sparks.Segments.Add(new(from - origin, from + travel - origin, start, 1f));
                    break;
                }

                var hit = ray.Results[0];
                // Leave room for the spark so the next cast starts outside both walls at a corner.
                var fraction = MathF.Max(hit.Fraction * 0.5f, hit.Fraction - 0.025f / travel.Length());
                var end = start + (1f - start) * fraction;

                // A zero-distance contact cannot advance the ray at a degenerate corner.
                if (end <= start)
                    break;

                var point = from + travel * fraction;
                sparks.Segments.Add(new(from - origin, point - origin, start, end));

                if (bounce == MaxBounces)
                    break;

                // Physics reports the normal in the broadphase's local space.
                var normal = hit.LocalNormal;
                if (Transform(hit.Entity).GridUid is { } grid)
                    normal = _transform.GetWorldRotation(grid).RotateVec(normal);

                // Only the remaining flight time changes. Reflection preserves speed.
                travel = Vector2.Reflect(travel, normal) * (1f - fraction);
                from = point;
                start = end;
            }
        }
    }
}
