// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.SingleUsePackage.Components;

/// <summary>
/// Keeps initial rewards inside an Openable item until its first opening. The package itself is preserved;
/// it is not a Storage and never accepts user-supplied contents, even after opening.
/// </summary>
/// <remarks>Requires Openable for initialization and interaction. Without it the component is inert.</remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SingleUsePackageComponent : Component
{
    /// <summary>Reserved ID for the sealed reward container, independent of auxiliary containers.</summary>
    public const string ContainerId = "single-use-package";

    /// <summary>
    /// Prototypes instantiated once during MapInit. Repeated entries create separate entities, including stacks.
    /// Configure before initialization; editing this list later cannot refill the package.
    /// </summary>
    [DataField]
    public List<EntProtoId> Contents = [];

    /// <summary>Internal container, with no insertion interaction, slots UI or storage grid.</summary>
    public Container Container = default!;

    /// <summary>True after the complete initial fill succeeds. Replicated to gate predicted opening.</summary>
    [DataField, AutoNetworkedField]
    public bool Filled;

    /// <summary>
    /// True after releasing the original contents. Guards repeated opening notifications and cannot be reset
    /// by closing Openable through administrative code. The same empty package remains in the world.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Released;

    /// <summary>Temporary authorization for one entity being inserted by the server's initial-fill routine.</summary>
    public EntityUid? InitializingItem;
}
