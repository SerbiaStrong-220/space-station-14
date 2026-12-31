// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Animals.PopulationPressure.Systems;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Animals.PopulationPressure.Components;

/// <summary>
/// Allows an overcrowded population of animals to fight nearby members of the same group.
/// </summary>
[RegisterComponent, Access(typeof(PopulationPressureSystem)), AutoGenerateComponentPause]
public sealed partial class PopulationPressureComponent : Component
{
    /// <summary>
    /// Animals only count and fight other animals in the same population group.
    /// </summary>
    [DataField(required: true)]
    public string Group = string.Empty;

    /// <summary>
    /// The only faction permitted for participation, excluding animals converted to another faction.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<NpcFactionPrototype> Faction;

    /// <summary>
    /// Excludes special descendants of participating prototypes, such as named pets.
    /// </summary>
    [DataField]
    public bool Enabled = true;

    /// <summary>
    /// Number of eligible animals within the search radius that may coexist without fighting.
    /// </summary>
    [DataField]
    public int PopulationLimit = 8;

    /// <summary>
    /// Radius used to estimate local population density, not the range of an attack.
    /// </summary>
    [DataField]
    public float Radius = 4f;

    /// <summary>
    /// Minimum interval between attempts to start a new fight.
    /// </summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(4);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;

    /// <summary>
    /// A participant cannot be drawn into another fight until this deadline passes.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextFight;
}
