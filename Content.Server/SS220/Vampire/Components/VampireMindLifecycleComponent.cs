// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Vampire.Components;

/// <summary>
/// Marks an assigned mind so a permanent body transfer can revoke its old curse.
/// </summary>
[RegisterComponent]
public sealed partial class VampireMindLifecycleComponent : Component
{
    /// <summary>
    /// Original cursed body, even when the mind is currently observing it.
    /// </summary>
    [ViewVariables]
    public EntityUid? Body;
}
