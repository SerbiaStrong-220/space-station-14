// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Spider;

/// <summary>
/// Index of anchored spider webs on a grid; used to skip unnecessary local barotrauma protection lookups.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class SpiderWebProtectionGridComponent : Component
{
    public readonly HashSet<EntityUid> Webs = new();
}
