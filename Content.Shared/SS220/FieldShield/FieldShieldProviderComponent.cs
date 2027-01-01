// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.TXT

using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.FieldShield;

[RegisterComponent]
[NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class FieldShieldProviderComponent : Component
{
    [DataField]
    [AutoNetworkedField]
    public bool LockOnEmp = true;

    [ViewVariables]
    [AutoNetworkedField]
    public TimeSpan UnLockAfterEmpTime;

    [DataField(required: true)]
    [AutoNetworkedField]
    public FieldShieldData ShieldData;

    [DataField(required: true)]
    [AutoNetworkedField]
    public FieldShieldRechargeData RechargeShieldData;

    [DataField(required: true)]
    [AutoNetworkedField]
    public FieldShieldLightData LightData;

    /// <summary>The actual inventory wearer, not the user of a toggle or verb.</summary>
    [AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>Localized mode ids and their minimum incoming damage.</summary>
    [DataField]
    public Dictionary<string, FixedPoint4> Modes = new();

    [DataField]
    [AutoNetworkedField]
    public string Mode = "field-shield-mode-any";
}
