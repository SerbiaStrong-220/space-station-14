// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.SetSelector;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedSetSelectorSystem))]
public sealed partial class SetSelectorComponent : Component
{
    /// <summary>
    /// List of sets available for selection
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<SelectableSetPrototype>> PossibleSets = [];

    /// <summary>
    /// Sound played when the user successfully confirms their selection.
    /// </summary>
    [DataField]
    public SoundCollectionSpecifier ApproveSound = new("storageRustle");

    /// <summary>
    /// Max number of sets you can select.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxSelectedSets = 2;

    /// <summary>
    /// Title field for selectable set ui.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId ToolName = "set-selector-window-title";

    /// <summary>
    /// Description field for selectable set ui.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId ToolDesc = "set-selector-window-description";

    /// <summary>
    /// What entity all the spawned items will appear inside of
    /// If null, will instead drop on the ground.
    /// </summary>
    [DataField]
    public EntProtoId? SpawnedStoragePrototype;
}
