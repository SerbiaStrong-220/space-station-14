// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.StaminaDamageConversion;

/// <summary>
/// Converts received physical damage into stamina damage.
/// </summary>
[RegisterComponent]
[NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StaminaDamageConversionComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<DamageTypePrototype>, float> ConversionDict = new()
    {
        ["Shock"] = 5f,
        ["Blunt"] = 1.2f,
    };

    /// <summary>
    /// Guards against feedback between stamina and damage conversion while handling synchronous events.
    /// </summary>
    public bool Converting;
}
