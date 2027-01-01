// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map;

namespace Content.Client.SS220.Audio;

/// <summary>Bounded, grid-local geometry shared by all audible sources on this client.</summary>
[RegisterComponent]
public sealed partial class AcousticGridComponent : Component
{
    public const int CacheSize = 65;
    public readonly float[] Edges = new float[CacheSize * CacheSize * 2];
    public Vector2i Origin;
    public bool CacheReady;
    public bool GeometryDirty = true;
    public uint Revision;
    public float TileSize = 1f;
    public MapId MapId;
    public Matrix3x2 LocalToMap;
    public Matrix3x2 MapToLocal;
}
