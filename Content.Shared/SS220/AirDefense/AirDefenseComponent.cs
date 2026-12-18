using Content.Shared.Research.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.AirDefense;

[RegisterComponent]
[NetworkedComponent]
public sealed partial class AirDefenseComponent : Component
{
    [DataField]
    public string TargetFixtureId = "fly-by";

    [DataField]
    public float DefaultMissProbability = 0.25f;

    [DataField]
    public Dictionary<ProtoId<TechnologyPrototype>, float> MissProbabilityByTechnology = new();

    [ViewVariables]
    public float CurrentMissProbability;

    [DataField]
    public EntityWhitelist Whitelist = new()
    {
        Tags = new()
        {
            "AirDefenseTarget",
        },
    };
}
