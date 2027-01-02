// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.SpiderQueen.Systems;

namespace Content.Server.SS220.SpiderQueen.Components;

/// <summary>
/// Marks a blue crystal created by spiders.
/// Used to track the crystal limit and disable gas spawning after the spider queen dies or is removed.
/// </summary>
[RegisterComponent, Access(typeof(SpiderCrystalSystem))]
public sealed partial class SpiderCrystalComponent : Component
{
    /// <summary>
    /// The spider that spawned this crystal.
    /// </summary>
    [ViewVariables]
    public EntityUid? Spawner;
}
