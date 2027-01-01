// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Zombies.Systems;
using Content.Shared.DoAfter;
using Content.Shared.SS220.Zombies.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Zombies.Components;

[RegisterComponent, Access(typeof(ZombieConversionSystem))]
public sealed partial class ZombieConversionComponent : Component
{
    [DataField]
    public EntProtoId ActionPrototype = "ActionZombieConvert";

    [DataField]
    public EntityUid? Action;

    /// <summary>
    /// Base duration, scaled by the normal SS220 DoAfter multiplier (4s × 0.75 = 3s).
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Runtime handle of the actor's current conversion, if one is active.
    /// </summary>
    public DoAfterId? ActiveConversion;
    public ZombieConvertDoAfterEvent? ActiveConversionEvent;
    public EntityUid? ActiveTarget;
}
