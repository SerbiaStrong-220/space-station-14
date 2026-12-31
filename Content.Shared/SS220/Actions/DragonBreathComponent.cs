// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;
using Content.Shared.Physics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Defines a sustained narrow line of fire executed by a world-target action timeline.
/// Gameplay checks are server-authoritative; the client independently clips cosmetic particle paths.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DragonBreathComponent : Component
{
    [DataField(required: true)]
    public TimeSpan Duration;

    [DataField(required: true)]
    public TimeSpan Interval;

    [DataField(required: true)]
    public float Range;

    /// <summary>Full width of the fire line in game units, centered on the selected direction.</summary>
    [DataField(required: true)]
    public float LineWidth;

    /// <summary>Heat damage dealt to each exposed damageable entity per pulse, before resistance.</summary>
    [DataField(required: true)]
    public float HeatDamage;

    /// <summary>Fire stacks added to a flammable target on each pulse.</summary>
    [DataField(required: true)]
    public float FireStacks;

    /// <summary>Cosmetic particle speed in game units per second; independent of the damage interval.</summary>
    [DataField]
    public float ParticleSpeed = 18f;

    /// <summary>Time between cosmetic emissions on the client.</summary>
    [DataField]
    public TimeSpan ParticleInterval = TimeSpan.FromSeconds(0.035);

    /// <summary>Number of native-size flame particles emitted along the centerline in each wave.</summary>
    [DataField]
    public int ParticlesPerEmission = 2;

    /// <summary>Wall and door collision layers shared by damage and cosmetic path checks.</summary>
    public const CollisionGroup ObstructionMask = CollisionGroup.Impassable | CollisionGroup.InteractImpassable;

    /// <summary>Sound loop for the stream, played once and stopped when the channel ends.</summary>
    [DataField]
    public SoundSpecifier? StreamSound = new SoundPathSpecifier("/Audio/Effects/fire.ogg");
}

public sealed partial class DragonBreathActionEvent : WorldTargetActionEvent;
