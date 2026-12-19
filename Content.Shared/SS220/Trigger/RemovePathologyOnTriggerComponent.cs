// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Pathology;
using Content.Shared.Trigger.Components.Effects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Trigger;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RemovePathologyOnTriggerComponent : BaseXOnTriggerComponent
{
    /// <summary>
    /// Used to define shat we will cure on usage.
    /// Curing is negative stack
    /// Adding is positive stack
    /// </summary>
    [DataField(required: true)]
    [AutoNetworkedField]
    public List<Dictionary<ProtoId<PathologyPrototype>, int>> CurePathologyStacksSelectors;

    /// <summary>
    /// Only one pathology of the priority lists is healed per trigger, besides the selectors.
    /// First goes a failed one from this list: it is lowered back to its first level like a repair surgery does,
    /// so a failure of a rotten organ is skipped, it can only be replaced.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public List<ProtoId<PathologyPrototype>> PriorityRegress = new();

    /// <summary>
    /// Stack count of a pathology lowered from <see cref="PriorityRegress"/>.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public int RegressStackCount = 1;

    /// <summary>
    /// If nothing from <see cref="PriorityRegress"/> was healed, the first present pathology from this list is removed.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public List<ProtoId<PathologyPrototype>> PriorityRemove = new();

    /// <summary>
    /// Pathologies of <see cref="PriorityRemove"/> that are removed only from this level,
    /// e.g. a burn is left to ointments and only its necrosis is removed.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public Dictionary<ProtoId<PathologyPrototype>, int> PriorityRemoveMinLevels = new();
}
