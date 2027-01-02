// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.SpiderQueen.Systems;

namespace Content.Server.SS220.SpiderQueen.Components;

/// <summary>
/// Stores spider crystals spawned by a specific spider.
/// </summary>
[RegisterComponent, Access(typeof(SpiderCrystalSystem))]
public sealed partial class SpiderCrystalProducerComponent : Component
{
    /// <summary>
    /// Maximum number of crystals this spider can have alive at once.
    /// When exceeded, the oldest crystal is removed.
    /// </summary>
    [DataField]
    public int MaxCrystals = 20;

    /// <summary>
    /// Active spider crystals spawned by this spider in spawn order.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Crystals = [];
}
