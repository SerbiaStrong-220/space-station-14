// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Akimbo.Components;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
public sealed partial class AkimboSkillComponent : Component
{
    /// <summary>
    /// The skill level of the user that is compared to <see cref="AkimboComponent.RequiredLevel"/>
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Level;

    [DataField]
    public EntityUid? UserUid;
}

[ByRefEvent]
public record struct AkimboSkillAddedEvent(EntityUid User);
