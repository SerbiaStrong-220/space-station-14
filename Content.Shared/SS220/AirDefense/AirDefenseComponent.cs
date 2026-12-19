// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Research.Prototypes;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.AirDefense;

[RegisterComponent]
[NetworkedComponent]
public sealed partial class AirDefenseComponent : Component
{
    /// <summary>
    /// Fixture of other body which will activate defense on collide with `airDefense` fixture
    /// </summary>
    [DataField]
    public string TargetFixtureId = SharedFlyBySoundSystem.FlyByFixture;

    /// <summary>
    /// Default miss chance
    /// </summary>
    [DataField]
    public float DefaultMissProbability = 0.25f;

    /// <summary>
    /// Hardcoded change of miss chance. For now contains only technology update.
    /// if you want to make something like it - better start making own system for that.
    /// and add to it upgraded components too.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<TechnologyPrototype>, float> MissProbabilityByTechnology = [];

    /// <summary>
    /// Cached miss probability. You should use it for getting current miss chance
    /// </summary>
    [ViewVariables]
    public float CurrentMissProbability;

    /// <summary>
    /// Whitelist for entity which collide  with `airDefence` fixture to be targeted
    /// </summary>
    [DataField]
    public EntityWhitelist Whitelist = new()
    {
        Tags = new()
        {
            "AirDefenseTarget",
        },
    };
}
