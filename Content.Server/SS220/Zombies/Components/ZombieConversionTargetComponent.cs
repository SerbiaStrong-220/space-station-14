// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Zombies.Systems;
using Content.Shared.DoAfter;
using Content.Shared.SS220.Zombies.Events;

namespace Content.Server.SS220.Zombies.Components;

/// <summary>
/// Reserves an infected target for one active conversion.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(ZombieConversionSystem))]
public sealed partial class ZombieConversionTargetComponent : Component
{
    /// <summary>
    /// Actor holding this target's reservation.
    /// </summary>
    public EntityUid Performer;

    /// <summary>
    /// Runtime handle used to check if the reservation is still active.
    /// </summary>
    public DoAfterId? DoAfter;
    public ZombieConvertDoAfterEvent? ConversionEvent;
}
