// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.SpiderQueen.Systems;

namespace Content.Server.SS220.SpiderQueen.Components;

/// <summary>
/// Stores the global state of spider crystals for the current round.
/// </summary>
[RegisterComponent, Access(typeof(SpiderCrystalSystem))]
public sealed partial class SpiderCrystalManagerComponent : Component
{
    /// <summary>
    /// Active spider crystals in spawn order.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Crystals = [];

    /// <summary>
    /// Whether the spider queen was lost this round and crystals can no longer generate gas.
    /// </summary>
    [ViewVariables]
    public bool QueenLost;
}
