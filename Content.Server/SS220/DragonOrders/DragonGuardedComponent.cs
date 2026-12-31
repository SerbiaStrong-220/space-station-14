// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.DragonOrders;

/// <summary>
/// Routes directed damage and termination events from a guarded entity.
/// Orders and the reverse index are kept by the dragon and DragonOrdersSystem.
/// </summary>
[RegisterComponent, Access(typeof(DragonOrdersSystem))]
public sealed partial class DragonGuardedComponent : Component
{
}
