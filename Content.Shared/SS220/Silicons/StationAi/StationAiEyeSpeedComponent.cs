// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Silicons.StationAi;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StationAiEyeSpeedComponent : Component
{
    [DataField(required: true)]
    public float MinSpeed;

    [DataField(required: true)]
    public float MaxSpeed;

    /// <summary>
    /// The selected normal flight speed, stored on the AI brain across eye replacements.
    /// Null uses the eye prototype's speed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? Speed;
}
