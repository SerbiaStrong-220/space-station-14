using Content.Shared.Silicons.StationAi;
using Robust.Shared.GameStates;

namespace Content.Shared.StationAi;

/// <summary>
/// Attached to entities that grant vision to the station AI, such as cameras.
/// </summary>
//SS220-station-ai-vision-expansion-optimization begin
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), Access(typeof(SharedStationAiSystem))]
//SS220-station-ai-vision-expansion-optimization end
public sealed partial class StationAiVisionComponent : Component
{
    /// <summary>
    /// Determines whether the entity is actively providing vision to the station AI.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    /// <summary>
    /// Determines whether the entity's vision is blocked by walls.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Occluded = true;

    /// <summary>
    /// Determines whether the entity needs to be receiving power to provide vision to the station AI.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool NeedsPower = false;

    /// <summary>
    /// Determines whether the entity needs to be anchored to provide vision to the station AI.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool NeedsAnchoring = false;

    /// <summary>
    /// Vision range in tiles.
    /// </summary>
    //SS220-station-ai-vision-expansion-optimization begin
    public const float DefaultRange = 7.5f;

    [DataField, AutoNetworkedField, ViewVariables(VVAccess.ReadOnly)]
    public float Range = DefaultRange;
    //SS220-station-ai-vision-expansion-optimization end
}
