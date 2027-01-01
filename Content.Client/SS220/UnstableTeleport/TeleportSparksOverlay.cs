// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

// Sparks and lightning: Made by Hvoev for SS220

using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.SS220.UnstableTeleport;

public sealed class TeleportSparksOverlay : Overlay
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> SparkShader = "UnstableTeleportRed";
    private readonly ShaderInstance _shader;
    private readonly RSI.State _sparks;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public TeleportSparksOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(SparkShader).Instance();
        _sparks = _entities.System<SpriteSystem>().GetState(
            new SpriteSpecifier.Rsi(new("SS220/Effects/bluespace_sparks.rsi"), "sparks"));
        _transform = _entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var query = _entities.EntityQueryEnumerator<TeleportSparksVisualsComponent, TransformComponent>();
        while (query.MoveNext(out _, out var sparks, out var xform))
        {
            if (sparks.Segments.Count == 0 || xform.MapID != args.MapId)
                continue;

            var age = (float) (_timing.CurTime - sparks.StartTime).TotalSeconds / sparks.Duration;
            if (age < 0f || age >= 1f)
                continue;

            var center = _transform.GetWorldPosition(xform);
            // Isolated 5x5, 3x3 and 1x1 sparks from the original burst, in frame-local pixels.
            var (frame, region, pixels) = age switch
            {
                < 0.32f => (3, new UIBox2(82, 45, 87, 50), 5f),
                < 0.78f => (6, new UIBox2(83, 38, 86, 41), 3f),
                _ => (12, new UIBox2(91, 19, 92, 20), 1f),
            };
            var texture = _sparks.GetFrame(RsiDirection.South, frame);
            var tint = Color.White.WithAlpha(MathF.Min(1f, (1f - age) * 4f));
            var size = new Vector2(pixels / EyeManager.PixelsPerMeter);
            // Four short, staggered discharges per burst phase, without per-frame randomness.
            var phase = age * 8f;
            var pulse = phase - MathF.Floor(phase);
            var active = (int) phase * 7 % 16;
            var sparkIndex = -1;
            handle.UseShader(_shader);
            foreach (var segment in sparks.Segments)
            {
                if (segment.Start == 0f)
                    sparkIndex++;

                if (age < segment.Start || age >= segment.End)
                    continue;

                var fraction = (age - segment.Start) / (segment.End - segment.Start);
                var pos = center + Vector2.Lerp(segment.From, segment.To, fraction);
                if (sparkIndex % 16 == active)
                    DrawArc(handle, center + segment.From, pos, pulse);

                handle.DrawTextureRectRegion(texture, Box2.CenteredAround(pos, size), tint, region);
            }

            handle.UseShader(null);
        }
    }

    private static void DrawArc(DrawingHandleWorld handle, Vector2 start, Vector2 tip, float pulse)
    {
        var path = tip - start;
        if (path.LengthSquared() < 0.01f)
            return;

        // Keep the arc on the current leg of the spark's flight, including after a bounce.
        var distance = path.Length();
        var length = MathF.Min(distance, 0.38f);
        var direction = path / distance;
        var side = new Vector2(-direction.Y, direction.X);
        var tail = tip - direction * length;
        var bend = side * (length * (pulse < 0.45f ? 0.18f : -0.15f));
        var a = tail + direction * (length * 0.32f) + bend;
        var b = tail + direction * (length * 0.54f) - bend;
        var c = tail + direction * (length * 0.78f) + bend * 0.6f;
        var color = new Color(1f, 0.16f, 0.12f, 1f - pulse * pulse);
        handle.DrawLine(tail, a, color);
        handle.DrawLine(a, b, color);
        handle.DrawLine(b, c, color);
        handle.DrawLine(c, tip, color);
        handle.DrawLine(b, b - bend * 1.6f + direction * (length * 0.12f), color.WithAlpha(color.A * 0.65f));
    }
}
