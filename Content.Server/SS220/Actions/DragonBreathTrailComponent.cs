// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Actions;

/// <summary>Residual fire on one tile. Each exposed entity is ignited once per patch.</summary>
[RegisterComponent, Access(typeof(DragonBreathSystem))]
public sealed partial class DragonBreathTrailComponent : Component
{
    [DataField]
    public float FireStacks = 0.75f;

    /// <summary>Original caster for ignition attribution while the entity still exists.</summary>
    public EntityUid? Caster;

    public readonly HashSet<EntityUid> IgnitedTargets = new();
}
