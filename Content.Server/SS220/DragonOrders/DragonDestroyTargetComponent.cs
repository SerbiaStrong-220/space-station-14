// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.DragonOrders;

/// <summary>
/// Marks a target of an outstanding Destroy order so its death or deletion ends that order.
/// </summary>
[RegisterComponent, Access(typeof(DragonOrdersSystem))]
public sealed partial class DragonDestroyTargetComponent : Component
{
    [DataField]
    public HashSet<EntityUid> Dragons = new();
}
