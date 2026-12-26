// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Akimbo.Components;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
public sealed partial class AkimboOwnerComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool IsOn;

    /// <summary>
    /// The skill level of the user that is compared to <see cref="AkimboComponent.RequiredLevel"/>
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Level;

    [DataField]
    public EntProtoId? AkimboAction = "ActionAkimboToggle";

    [DataField, AutoNetworkedField]
    public EntityUid? AkimboActionEntity;
}

public sealed partial class AkimboToggleActionEvent : InstantActionEvent;
