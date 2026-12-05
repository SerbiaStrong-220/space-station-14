// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Audio;

public sealed partial class SoundOcclusionSystem
{
    internal const int RayBudgetPerFrame = 64;
    internal const int GeometryRayBudget = 48;
    internal const int NodeBudgetPerFrame = 256;
    internal const float DistanceLoss = 0.7f;

    private static readonly Vector2i[] Neighbours = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    internal static void InvalidateGeometry(AcousticGridComponent geometry)
    {
        geometry.Revision++;
        geometry.GeometryDirty = true;
    }

    internal static void PrepareGeometry(AcousticGridComponent geometry, Vector2i listenerCell)
    {
        var margin = new Vector2i(AcousticListenerComponent.Radius + 1, AcousticListenerComponent.Radius + 1);
        var min = listenerCell - margin - geometry.Origin;
        var max = listenerCell + margin - geometry.Origin;
        if (!geometry.CacheReady || min.X < 0 || min.Y < 0 ||
            max.X >= AcousticGridComponent.CacheSize || max.Y >= AcousticGridComponent.CacheSize)
        {
            geometry.Origin = listenerCell - new Vector2i(AcousticGridComponent.CacheSize / 2, AcousticGridComponent.CacheSize / 2);
            geometry.CacheReady = true;
            InvalidateGeometry(geometry);
        }

        if (!geometry.GeometryDirty)
            return;

        Array.Fill(geometry.Edges, float.NaN);
        geometry.GeometryDirty = false;
    }

    internal static void ResetPropagation(AcousticListenerComponent listener, AcousticGridComponent geometry, Vector2i cell)
    {
        listener.Generation++;
        listener.Revision = geometry.Revision;
        listener.Cell = cell;
        listener.Origin = cell - new Vector2i(AcousticListenerComponent.Radius, AcousticListenerComponent.Radius);
        listener.PendingNode = -1;
        listener.PendingDirection = 0;
        listener.LinkReady = false;
        listener.SourceCursor = 0;
        listener.FieldReady = true;
        Array.Fill(listener.Costs, float.PositiveInfinity);
        Array.Clear(listener.Settled);
        listener.Frontier.Clear();
        var center = AcousticListenerComponent.CellCount / 2;
        listener.Costs[center] = 0f;
        listener.Frontier.Enqueue(center, 0f);
    }

    // The main client thread writes this field; audio workers only read settled costs afterwards.
    internal static int AdvancePropagation(
        Entity<MapGridComponent> grid,
        AcousticGridComponent geometry,
        AcousticListenerComponent listener,
        Func<Entity<MapGridComponent>, Vector2i, bool> hasFloor,
        Func<Entity<MapGridComponent>, AcousticGridComponent, Vector2i, Vector2i, float> traceEdge,
        ref int rayBudget,
        int nodeBudget)
    {
        var visits = 0;
        while (visits < nodeBudget)
        {
            if (listener.PendingNode < 0)
            {
                if (!listener.Frontier.TryDequeue(out var index, out var cost))
                    break;

                visits++;
                if (listener.Settled[index] || cost > listener.Costs[index])
                    continue;

                listener.Settled[index] = true;
                listener.PendingNode = index;
                listener.PendingDirection = 0;
            }

            var current = listener.PendingNode;
            var cell = listener.Origin + new Vector2i(current % AcousticListenerComponent.Width, current / AcousticListenerComponent.Width);
            for (; listener.PendingDirection < Neighbours.Length; listener.PendingDirection++)
            {
                var nextCell = cell + Neighbours[listener.PendingDirection];
                var next = FieldIndex(listener, nextCell);
                if (next < 0 || listener.Settled[next] || !hasFloor(grid, nextCell))
                    continue;

                var edgeIndex = EdgeIndex(geometry, cell, nextCell);
                DebugTools.Assert(edgeIndex >= 0);
                var occlusion = geometry.Edges[edgeIndex];
                if (float.IsNaN(occlusion))
                {
                    if (rayBudget <= 0)
                        return visits;

                    rayBudget--;
                    occlusion = traceEdge(grid, geometry, cell, nextCell);
                    DebugTools.Assert(float.IsFinite(occlusion) && occlusion >= 0f);
                    geometry.Edges[edgeIndex] = occlusion;
                }

                var cost = listener.Costs[current] + DistanceLoss * listener.TileSize + occlusion;
                if (cost >= listener.Costs[next])
                    continue;

                listener.Costs[next] = cost;
                listener.Frontier.Enqueue(next, cost);
            }

            listener.PendingNode = -1;
        }

        return visits;
    }

    internal static int FieldIndex(AcousticListenerComponent listener, Vector2i cell)
    {
        var local = cell - listener.Origin;
        return local.X < 0 || local.Y < 0 || local.X >= AcousticListenerComponent.Width || local.Y >= AcousticListenerComponent.Width
            ? -1 : local.Y * AcousticListenerComponent.Width + local.X;
    }

    internal static int EdgeIndex(AcousticGridComponent geometry, Vector2i from, Vector2i to)
    {
        var origin = new Vector2i(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y)) - geometry.Origin;
        if (origin.X < 0 || origin.Y < 0 || origin.X >= AcousticGridComponent.CacheSize || origin.Y >= AcousticGridComponent.CacheSize)
            return -1;

        return (origin.Y * AcousticGridComponent.CacheSize + origin.X) * 2 + (from.X == to.X ? 1 : 0);
    }

    internal static float ResolveOcclusion(AcousticListenerComponent listener, AcousticSourceComponent source, float distance)
    {
        if (source.Cell < 0 || !listener.LinkReady || !listener.Settled[source.Cell])
            return source.DirectOcclusion;

        var listenerLinkDistance = Vector2.Distance(listener.LocalPosition, ((Vector2) listener.Cell + new Vector2(0.5f)) * listener.TileSize);
        var indirect = listener.Costs[source.Cell] + listener.LinkOcclusion + source.LinkOcclusion +
            DistanceLoss * (source.LinkDistance + listenerLinkDistance - distance);
        return MathF.Min(source.DirectOcclusion, MathF.Max(0f, indirect));
    }
}
