// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Trigger.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Clothing;

/// <summary>
/// Clothing that sets off everything in its storage when triggered or when its wearer dies.
/// Works only once and only while worn by a mob.
/// </summary>
[RegisterComponent]
public sealed partial class ExplosiveClothingComponent : Component
{
    /// <summary>
    /// Trigger keys to try on each stored item, in order, until one of them has an effect.
    /// </summary>
    /// <remarks>
    /// "timer" goes first: on timed explosives the default key would only start the countdown.
    /// </remarks>
    [DataField]
    public List<string> TriggerKeys = new() { "timer", TriggerSystem.DefaultTriggerKey };

    /// <summary>
    /// Action given to the wearer until the clothing is used.
    /// </summary>
    [DataField]
    public EntProtoId? Action;

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public bool Used;
}
