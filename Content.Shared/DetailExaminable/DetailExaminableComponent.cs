using Robust.Shared.GameStates;

namespace Content.Shared.DetailExaminable;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DetailExaminableComponent : Component
{
    [DataField, AutoNetworkedField] //SS220-laser-gun-update
    public string Content = string.Empty;

    //SS220-laser-gun-update begin
    /// <summary>Localized text for authored items. Character flavor text continues to use <see cref="Content"/> verbatim.</summary>
    [DataField, AutoNetworkedField]
    public LocId? ContentLoc;
    //SS220-laser-gun-update end
}
