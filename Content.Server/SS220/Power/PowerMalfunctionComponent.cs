// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Power;

/// <summary>
/// Stores repairable power controller faults, independently of Malf AI ownership and CPU generation.
/// </summary>
/// <remarks>
/// Faults persist until repaired. A fault can affect only the controller indicator or also disable power transmission.
/// Malf AI capture is tracked separately by <see cref="Content.Shared.SS220.MalfAI.MalfAiHackedApcComponent"/>.
/// </remarks>
[RegisterComponent]
public sealed partial class PowerMalfunctionComponent : Component
{
    /// <summary>
    /// Whether the controller has an unrepaired fault. Does not indicate Malf AI capture.
    /// </summary>
    [DataField]
    public bool Faulty;

    /// <summary>
    /// Whether this fault disabled power transmission through the network battery.
    /// </summary>
    [DataField]
    public bool PowerDisabled;

    /// <summary>
    /// Network battery state to restore after repairing a power-disabling fault.
    /// Only used while <see cref="PowerDisabled"/> is true.
    /// </summary>
    [DataField]
    public bool PreviouslyEnabled;

    /// <summary>
    /// Time required to repair the controller with a pulsing tool after supplying all required cables.
    /// </summary>
    [DataField]
    public TimeSpan RepairDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Cable stack types required for repair. One unit of each type is consumed; an empty set requires no cables.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<StackPrototype>> RequiredCables = [];

    /// <summary>
    /// Required cable types already supplied for the current repair.
    /// Cleared when repaired or when a new fault first appears.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<StackPrototype>> InsertedCables = [];

    /// <summary>
    /// Changes when a fault is applied, the controller is captured, or a repair finishes.
    /// A repair must match this revision so that it cannot clear a newer fault or capture.
    /// </summary>
    [DataField]
    public int Revision;
}
