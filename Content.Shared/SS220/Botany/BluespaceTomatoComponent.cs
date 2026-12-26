// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Botany;

/// <summary>
/// Configures a bluespace tomato's potency-based teleport on use or impact
/// and the fixed distance its eater moves with each bite.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BluespaceTomatoComponent : Component
{
    /// <summary>
    /// Fallback potency used only when the fruit's Appearance data lacks
    /// <see cref="Content.Shared.Botany.ProduceVisuals.Potency"/>, for example
    /// when the fruit was spawned directly instead of harvested.
    /// </summary>
    [DataField]
    public float DefaultPotency = 10f;

    [DataField(required: true)]
    public float MinPotency;

    [DataField(required: true)]
    public float MaxPotency;

    /// <summary>Minimum distance at any potency, in tiles.</summary>
    [DataField(required: true)]
    public float MinRange;

    /// <summary>Upper distance limit at minimum potency, in tiles.</summary>
    [DataField(required: true)]
    public float BaseRange;

    /// <summary>Upper distance limit at maximum potency, in tiles.</summary>
    [DataField(required: true)]
    public float MaxRange;

    [DataField(required: true)]
    public float BiteRange;

    /// <summary>
    /// Server-only runtime state, never configured in YAML. Set before a use or
    /// impact teleport to prevent repeated activations. Cleared on failure and
    /// kept on success until the fruit is deleted.
    /// </summary>
    public bool TeleportSpent;
}
