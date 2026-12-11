// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map;

namespace Content.Client.SS220.Audio;

/// <summary>Incremental propagation field and reusable work buffers belonging to the local listener.</summary>
[RegisterComponent]
public sealed partial class AcousticListenerComponent : Component
{
    public const int Radius = 15;
    public const int Width = Radius * 2 + 1;
    public const int CellCount = Width * Width;
    public readonly float[] Costs = new float[CellCount];
    public readonly bool[] Settled = new bool[CellCount];
#if DEBUG
    public readonly int[] DebugParents = new int[CellCount];
#endif
    // Binary min-heap ordered by cost; capacity is reused between field rebuilds.
    public readonly List<(int Index, float Cost)> Frontier = new(CellCount * 4);
    public EntityUid? Grid;
    public uint Revision;
    public float TileSize = 1f;
    public float RayLength;
    public uint Generation;
    public Vector2i Origin;
    public Vector2i Cell;
    public MapCoordinates Position;
    public Vector2 LocalPosition;
    public bool FieldReady;
    public bool LinkReady;
    public float LinkOcclusion;
    public int PendingNode = -1;
    public int PendingDirection;
    public int SourceCursor;
    public int LastRayCount;
    public int LastNodeVisits;
    public AcousticEnvironment Environment;
    public EntityUid? Auxiliary;
    public EntityUid? Effect;
}
