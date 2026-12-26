// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.SS220.CustomFoV;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.CustomFoV;

public sealed class CustomFoVOverlay : Overlay
{
    private readonly IEntityManager _entMan;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly MapSystem _map;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    private readonly SpriteSpecifier _fovCorner;
    private readonly ShaderInstance _shader;
    private readonly Dictionary<EntityUid, GridFrame> _grids = [];
    private readonly Stack<Dictionary<Vector2i, Entity<TransformComponent>>> _tileBuffers = [];

    private static readonly ProtoId<ShaderPrototype> ShaderProtoId = "unshaded";
    private static readonly Vector2 CornerOrigin = new(-0.5f, -0.5f);
    private const byte SouthWest = 1 << 0;
    private const byte SouthEast = 1 << 1;
    private const byte NorthEast = 1 << 2;
    private const byte NorthWest = 1 << 3;

    internal CustomFoVOverlay(EntityManager entMan, IPrototypeManager prototype)
    {
        _entMan = entMan;
        _fovCorner = new SpriteSpecifier.Texture(new("SS220/Misc/fov_corner.png"));
        _map = entMan.System<MapSystem>();
        _sprite = entMan.System<SpriteSystem>();
        _transform = entMan.System<SharedTransformSystem>();
        _shader = prototype.Index(ShaderProtoId).InstanceUnique();
        ZIndex = (int) Shared.DrawDepth.DrawDepth.WallFovOverlay;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { DrawFov: true } eye)
        {
            ClearCandidates();
            return;
        }

        var texture = _sprite.Frame0(_fovCorner);
        var handle = args.WorldHandle;
        // DrawTexture places the quad at CornerOrigin in world units. Its furthest corner
        // bounds it under any rotation; round up to at least one metre for precision at edges.
        var textureSize = texture.Size / (float) EyeManager.PixelsPerMeter;
        var extent = Vector2.Max(Vector2.Abs(CornerOrigin), Vector2.Abs(CornerOrigin + textureSize));
        var margin = MathF.Max(1f, extent.Length() + 0.01f);
        var visibleBounds = args.WorldAABB.Enlarged(margin);

        try
        {
            CollectCandidates(args.MapId, args.WorldAABB, margin);
            handle.UseShader(_shader);
            try
            {
                foreach (var grid in _grids.Values)
                {
                    if (grid.Entities is not { } objMap)
                        continue;

                    // The grid rotation is common to all corners drawn on this grid this frame.
                    var swRotation = Matrix3Helpers.CreateTransform(Vector2.Zero, grid.Rotation + Angle.FromDegrees(0));
                    var seRotation = Matrix3Helpers.CreateTransform(Vector2.Zero, grid.Rotation + Angle.FromDegrees(90));
                    var neRotation = Matrix3Helpers.CreateTransform(Vector2.Zero, grid.Rotation + Angle.FromDegrees(180));
                    var nwRotation = Matrix3Helpers.CreateTransform(Vector2.Zero, grid.Rotation + Angle.FromDegrees(270));

                    foreach (var (pos, entityEntry) in objMap)
                    {
                        var worldPosition = _transform.GetWorldPosition(entityEntry.Comp);
                        // Keep off-screen neighbours in the tile map, but do not draw them.
                        if (!visibleBounds.Contains(worldPosition))
                            continue;

                        var inverse = TranslateInverseRotation(grid.InverseRotation, worldPosition);
                        var relativeEye = Vector2.Transform(eye.Position.Position, inverse);
                        var corners = GetCornerMask(relativeEye,
                            objMap.ContainsKey(pos + Vector2i.Down),
                            objMap.ContainsKey(pos + Vector2i.Up),
                            objMap.ContainsKey(pos + Vector2i.Right),
                            objMap.ContainsKey(pos + Vector2i.Left));

                        if ((corners & SouthWest) != 0)
                            DrawFoVCorner(handle, texture, worldPosition, swRotation);
                        if ((corners & SouthEast) != 0)
                            DrawFoVCorner(handle, texture, worldPosition, seRotation);
                        if ((corners & NorthEast) != 0)
                            DrawFoVCorner(handle, texture, worldPosition, neRotation);
                        if ((corners & NorthWest) != 0)
                            DrawFoVCorner(handle, texture, worldPosition, nwRotation);
                    }
                }
            }
            finally
            {
                handle.UseShader(null);
                handle.SetTransform(Matrix3x2.Identity);
            }
        }
        finally
        {
            ClearCandidates();
        }
    }

    /// <summary>
    /// Collects eligible walls on this map in the viewport's grid-local tile bounds plus
    /// one cardinal-neighbour ring. The original enumeration order selects the first wall in a tile.
    /// </summary>
    internal void CollectCandidates(MapId mapId, Box2 worldAabb, float margin = 1f)
    {
        ClearCandidates();
        var customFovQuery = _entMan.AllEntityQueryEnumerator<FoVOverlayComponent>();
        var occluderQuery = _entMan.GetEntityQuery<OccluderComponent>();
        var xformQuery = _entMan.GetEntityQuery<TransformComponent>();
        var gridQuery = _entMan.GetEntityQuery<MapGridComponent>();

        while (customFovQuery.MoveNext(out var entity, out _))
        {
            if (!xformQuery.TryGetComponent(entity, out var xform) || xform.MapID != mapId ||
                !xform.Anchored || xform.GridUid is not { Valid: true } gridUid)
            {
                continue;
            }
            if (!occluderQuery.TryGetComponent(entity, out var occluder) || !occluder.Enabled)
                continue;

            if (!_grids.TryGetValue(gridUid, out var grid))
            {
                if (!gridQuery.TryGetComponent(gridUid, out var gridComp) || gridComp.TileSize == 0 ||
                    !xformQuery.TryGetComponent(gridUid, out var gridXform) || gridXform.MapID != mapId)
                {
                    continue;
                }

                var gridPosition = _transform.GetWorldPosition(gridXform);
                var gridRotation = _transform.GetWorldRotation(gridUid);
                var inverseRotation = Matrix3Helpers.CreateInverseTransform(Vector2.Zero, gridRotation);
                var inverseGrid = TranslateInverseRotation(inverseRotation, gridPosition);
                grid = new GridFrame
                {
                    Grid = gridComp,
                    Rotation = gridRotation,
                    InverseRotation = inverseRotation,
                    Bounds = GetCandidateTiles(worldAabb, inverseGrid, gridComp.TileSize, margin),
                };
                _grids.Add(gridUid, grid);
            }

            var tile = _map.CoordinatesToTile(gridUid, grid.Grid, xform.Coordinates);
            if (!ContainsTile(grid.Bounds, tile))
                continue;

            if (grid.Entities == null)
            {
                grid.Entities = _tileBuffers.TryPop(out var buffer) ? buffer : [];
                _grids[gridUid] = grid;
            }
            grid.Entities.TryAdd(tile, new Entity<TransformComponent>(entity, xform));
        }
    }

    internal bool HasCandidate(EntityUid gridUid, Vector2i tile)
    {
        return _grids.TryGetValue(gridUid, out var grid) && grid.Entities != null && grid.Entities.ContainsKey(tile);
    }

    internal bool TryGetCandidate(EntityUid gridUid, Vector2i tile, out EntityUid entity)
    {
        entity = default;
        if (!_grids.TryGetValue(gridUid, out var grid) || grid.Entities == null || !grid.Entities.TryGetValue(tile, out var candidate))
            return false;

        entity = candidate.Owner;
        return true;
    }

    internal void ClearCandidates()
    {
        foreach (var grid in _grids.Values)
        {
            if (grid.Entities is not { } buffer)
                continue;

            // Pooled dictionaries keep storage, not entity references or geometry from previous frames.
            buffer.Clear();
            _tileBuffers.Push(buffer);
        }
        _grids.Clear();
    }

    internal static (Vector2i Min, Vector2i Max) GetCandidateTiles(Box2 worldAabb, Matrix3x2 inverseGridTransform,
        ushort tileSize, float margin = 1f)
    {
        // TransformBox encloses all four corners, including when a grid or the viewport is rotated.
        var localBounds = inverseGridTransform.TransformBox(worldAabb).Enlarged(margin);
        // Expand in tile space, rather than assuming one tile is always one metre or that an
        // anchored entity is centred. This also keeps every duplicate within each candidate tile.
        return ((localBounds.BottomLeft / tileSize).Floored() - Vector2i.One,
            (localBounds.TopRight / tileSize).Floored() + Vector2i.One);
    }

    internal static bool ContainsTile((Vector2i Min, Vector2i Max) bounds, Vector2i tile)
    {
        return tile.X >= bounds.Min.X && tile.X <= bounds.Max.X &&
               tile.Y >= bounds.Min.Y && tile.Y <= bounds.Max.Y;
    }

    /// <summary>Reuse the inverse rotation while preserving the original inverse matrix's floating-point operations.</summary>
    internal static Matrix3x2 TranslateInverseRotation(Matrix3x2 inverseRotation, Vector2 worldPosition)
    {
        var cos = inverseRotation.M11;
        var sin = inverseRotation.M21;
        inverseRotation.M31 = -(worldPosition.X * cos + worldPosition.Y * sin);
        inverseRotation.M32 = worldPosition.X * sin - worldPosition.Y * cos;
        return inverseRotation;
    }

    internal static byte GetCornerMask(Vector2 relativeEye, bool southNeighbor, bool northNeighbor,
        bool eastNeighbor, bool westNeighbor)
    {
        // The original comparisons used Sign(relativeEye +/- 0.5). Keep the arithmetic order
        // at the exact edge so the shadow decision does not change on rotated walls.
        var southShadowed = relativeEye.Y + 0.5f > 0;
        var northShadowed = relativeEye.Y - 0.5f < 0;
        var eastShadowed = relativeEye.X - 0.5f < 0;
        var westShadowed = relativeEye.X + 0.5f > 0;
        var southObscured = southShadowed || southNeighbor;
        var northObscured = northShadowed || northNeighbor;
        var eastObscured = eastShadowed || eastNeighbor;
        var westObscured = westShadowed || westNeighbor;

        byte corners = 0;
        if (southObscured && westObscured && (southShadowed || westShadowed))
            corners |= SouthWest;
        if (southObscured && eastObscured && (southShadowed || eastShadowed))
            corners |= SouthEast;
        if (northObscured && eastObscured && (northShadowed || eastShadowed))
            corners |= NorthEast;
        if (northObscured && westObscured && (northShadowed || westShadowed))
            corners |= NorthWest;
        return corners;
    }

    private static void DrawFoVCorner(DrawingHandleWorld handle, Texture texture, Vector2 worldPosition, Matrix3x2 rotation)
    {
        handle.SetTransform(TranslateRotation(rotation, worldPosition));
        handle.DrawTexture(texture, CornerOrigin);
    }

    internal static Matrix3x2 TranslateRotation(Matrix3x2 rotation, Vector2 worldPosition)
    {
        rotation.M31 = worldPosition.X;
        rotation.M32 = worldPosition.Y;
        return rotation;
    }

    private struct GridFrame
    {
        public required MapGridComponent Grid;
        public required Angle Rotation;
        public required Matrix3x2 InverseRotation;
        public required (Vector2i Min, Vector2i Max) Bounds;
        public Dictionary<Vector2i, Entity<TransformComponent>>? Entities;
    }
}
