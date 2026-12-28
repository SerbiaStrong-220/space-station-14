// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Vampire.Components;

/// <summary>
/// The exact reserve and capacity for the owner's HUD tooltip. Other clients never receive this state.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VampireBloodAlertComponent : Component
{
    [AutoNetworkedField]
    [ViewVariables]
    public int Amount;

    [AutoNetworkedField]
    [ViewVariables]
    public int Capacity;

    public override bool SendOnlyToOwner => true;
}
