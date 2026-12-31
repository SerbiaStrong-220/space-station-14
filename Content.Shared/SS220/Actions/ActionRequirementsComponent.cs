// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using Content.Shared.Mobs;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Optional performer and target requirements for an action.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ActionRequirementsComponent : Component
{
    /// <summary>Requires wizard clothing in both the head and outer clothing slots.</summary>
    [DataField]
    public bool RequiresWizardClothes;

    /// <summary>Requires an enabled speech component and no mute.</summary>
    [DataField]
    public bool RequiresSpeech;

    /// <summary>Minimum number of empty hands required to use the action.</summary>
    [DataField]
    public int RequiredFreeHands;

    /// <summary>Prevents a pacified performer from using this action.</summary>
    [DataField]
    public bool BlockedWhenPacified;

    /// <summary>
    /// Raw stamina units spent on successful execution, without combat damage modifiers.
    /// The performer must have stamina and remain below stamina critical after paying.
    /// </summary>
    [DataField]
    public float StaminaCost;

    /// <summary>Rejects targets with an active SSD indicator.</summary>
    [DataField]
    public bool BlocksSsdTargets;

    /// <summary>Allowed mob states; an empty set does not restrict target state.</summary>
    [DataField]
    public HashSet<MobState> AllowedTargetStates = new();
}
