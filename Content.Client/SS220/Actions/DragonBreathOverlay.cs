// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Actions;

/// <summary>Draws moving animated flame sprites at their native pixel size, without local or networked entities.</summary>
public sealed class DragonBreathOverlay : Overlay
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IResourceCache _resources = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private readonly ShaderInstance _shader;
    private readonly RSI.State _flame;
    private readonly RSI.State _ember;

    private const float FadeSeconds = 0.12f;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public DragonBreathOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(UnshadedShader).InstanceUnique();
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Effects;
        _flame = GetState("/Textures/SS220/Effects/dragon_breath.rsi", "small");
        _ember = GetState("/Textures/SS220/Effects/tg_dragon_fire.rsi", "fire");
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var bounds = args.WorldAABB.Enlarged(1f);
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        var query = _entities.EntityQueryEnumerator<DragonBreathParticlesComponent>();
        while (query.MoveNext(out _, out var emitter))
        {
            foreach (var particle in emitter.Particles)
            {
                if (particle.Map != args.MapId || !bounds.Contains(particle.Position))
                    continue;

                var texture = GetFrame(particle);
                var center = particle.Position - texture.Size / (2f * EyeManager.PixelsPerMeter);
                var alpha = Math.Clamp((particle.Lifetime - particle.Age) / FadeSeconds, 0f, 1f);
                handle.DrawTexture(texture, center, particle.Rotation, Color.White.WithAlpha(alpha));
            }
        }

        handle.UseShader(null);
    }

    private Texture GetFrame(DragonBreathParticle particle)
    {
        var state = particle.UseEmber ? _ember : _flame;
        if (state.AnimationLength <= 0)
            return state.Frame0;

        // Both particles are single-direction states; the draw rotation follows the stream.
        // Sample their authored frame delays rather than accelerating the animation.
        var time = (particle.Age + particle.AnimationPhase * state.AnimationLength) % state.AnimationLength;
        var frame = 0;
        while (frame < state.DelayCount - 1 && time >= state.GetDelay(frame))
        {
            time -= state.GetDelay(frame++);
        }

        return state.GetFrame(RsiDirection.South, frame);
    }

    private RSI.State GetState(string path, RSI.StateId id)
    {
        var rsi = _resources.GetResource<RSIResource>(path).RSI;
        if (!rsi.TryGetState(id, out var state))
            throw new InvalidOperationException($"Dragon breath particle sprite state {id} is missing in {path}.");

        return state;
    }

    protected override void DisposeBehavior()
    {
        _shader.Dispose();
        base.DisposeBehavior();
    }
}
