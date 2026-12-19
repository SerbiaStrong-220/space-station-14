// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Body;

/// <summary>
/// Gives the body the components while the organ is inside it, e.g. the night vision of tajaran eyes.
/// </summary>
[RegisterComponent]
public sealed partial class OrganBodyComponentsComponent : Component
{
    [DataField(required: true)]
    public ComponentRegistry Components = new();

    /// <summary>
    /// Names of the components this organ gave, the ones the body already had are not taken away with the organ.
    /// </summary>
    [ViewVariables]
    public HashSet<string> AddedComponents = new();
}
