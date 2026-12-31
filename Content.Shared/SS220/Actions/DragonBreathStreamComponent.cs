// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Server-replicated presentation of a currently active breath. Clients emit their own animated
/// particles from this state, without creating networked objects or applying gameplay effects.
/// </summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class DragonBreathStreamComponent : Component
{
    /// <summary>Action that owns this stream; used to reject aim requests from stale casts.</summary>
    [AutoNetworkedField]
    public NetEntity Action;

    [AutoNetworkedField]
    public Vector2 Direction;

    [AutoNetworkedField]
    public float Range;

    [AutoNetworkedField]
    public float LineWidth;

    [AutoNetworkedField]
    public float ParticleSpeed;

    [AutoNetworkedField]
    public TimeSpan ParticleInterval;

    [AutoNetworkedField]
    public int ParticlesPerEmission;

    [AutoNetworkedField, AutoPausedField]
    public TimeSpan EndsAt;
}
