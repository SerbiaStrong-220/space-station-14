// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client.SS220.Actions;

/// <summary>Client-only particles and emission timing for a replicated dragon breath stream.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class DragonBreathParticlesComponent : Component
{
    public TimeSpan NextEmission;
    public TimeSpan NextAimUpdate;
    public NetCoordinates? LastAimTarget;
    public NetEntity StreamAction;
    public TimeSpan StreamEndsAt;
    public Angle? VisualAim;
    public readonly List<DragonBreathParticle> Particles = new();
}

/// <summary>A moving cosmetic flame, with no physics or server entity.</summary>
public record struct DragonBreathParticle(MapId Map, Vector2 Position, Vector2 Velocity, Angle Rotation,
    float Age, float Lifetime, float AnimationPhase, bool UseEmber);
