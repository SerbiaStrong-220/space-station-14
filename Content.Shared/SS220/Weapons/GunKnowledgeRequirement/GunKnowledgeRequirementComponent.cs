// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Experience;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Weapons.GunKnowledgeRequirement;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GunKnowledgeRequirementComponent : Component
{
    /// <summary>
    /// Any one of these knowledges allows use. An empty set allows everyone.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<KnowledgePrototype>> RequiredKnowledges = [];
}
