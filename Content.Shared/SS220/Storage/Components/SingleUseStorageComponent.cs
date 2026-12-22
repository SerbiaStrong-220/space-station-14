// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Storage.Systems;
using Content.Shared.Storage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Storage.Components;

/// <summary>
/// Turns an existing <see cref="StorageComponent"/> into a one-time delivery container managed by
/// <see cref="SingleUseStorageSystem"/>. Items can leave after the initial fill, but no new items may enter.
/// </summary>
/// <remarks>
/// Does not create storage by itself. Without Storage this modifier is inert.
/// Appearance and the storage UI are optional; the insertion restriction is enforced below the UI layer.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SingleUseStorageComponent : Component
{
    /// <summary>
    /// Initial item prototypes to spawn once at map initialization. Repeat a prototype to request multiple items.
    /// Their real shapes determine the grid; an empty list immediately attempts to complete the empty lifetime.
    /// Configure before filling, and do not also use another storage-filling component on the same entity.
    /// </summary>
    [DataField]
    public List<EntProtoId> Contents = new();

    /// <summary>
    /// Whether the complete initial fill succeeded. Permanently blocks further insertion and initialization,
    /// even while some original items remain. Replicated so client-side interaction checks use the same state.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Filled;

    /// <summary>
    /// Whether emptying the container completed its lifetime. Disables storage interaction and selects the
    /// used appearance. Remains false if a completion-attempt subscriber vetoes that transition.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Used;

    /// <summary>
    /// Temporary server-side authorization for the one item currently inserted by the initial-fill routine.
    /// Null outside that operation; intentionally neither serialized nor replicated. It cannot reopen filled storage.
    /// </summary>
    public EntityUid? InitializingItem;
}
