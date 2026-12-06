// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Map;

namespace Content.Client.SS220.Audio;

/// <summary>
/// The emitter's own cached endpoint checks. Shared by its streams, never written by parallel audio workers.
/// Endpoint rays are necessary because thin windows can split a single propagation cell.
/// </summary>
[RegisterComponent]
public sealed partial class AcousticSourceComponent : Component
{
    public EntityUid? Listener;
    public uint Generation;
    public uint Revision;
    public MapCoordinates Position;
    public MapCoordinates ListenerPosition;
    public float DirectOcclusion;
    public float LinkOcclusion;
    public float LinkDistance;
    public int Cell = -1;
    public int NeighbourLinkCount;
    public readonly (int Cell, float Occlusion, float Distance)[] NeighbourLinks = new (int, float, float)[4];
}
