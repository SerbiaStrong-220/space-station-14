// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System;
using System.Diagnostics;
using System.Numerics;
using Content.Client.SS220.Audio;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Tests.SS220.Audio;

[TestFixture]
public sealed class AcousticPropagationTest
{
    private static readonly Func<Entity<MapGridComponent>, Vector2i, bool> Floor = (_, cell) => Math.Abs(cell.X) <= 6 && Math.Abs(cell.Y) <= 6;
    private static readonly Func<Entity<MapGridComponent>, AcousticGridComponent, Vector2i, Vector2i, float> Clear = (_, _, _, _) => 0f;

    [Test]
    public void OpenDoorProvidesALongerButLessOccludedRoute()
    {
        var (geometry, listener) = Create(new Vector2i(-2, 0));
        Build(geometry, listener, Floor, (_, _, from, to) => Wall(from, to, true));
        var source = Source(listener, new Vector2i(2, 0), 32f);
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 4f), Is.EqualTo(4f * SoundOcclusionSystem.DistanceLoss).Within(0.001f));
    }

    [Test]
    public void ClosingDoorImmediatelyInvalidatesOldRoutes()
    {
        var (geometry, listener) = Create(new Vector2i(-2, 0));
        Build(geometry, listener, Floor, (_, _, from, to) => Wall(from, to, true));
        var source = Source(listener, new Vector2i(2, 0), 32f);
        var uid = new EntityUid(1);
        source.Listener = uid;
        source.Generation = listener.Generation;
        source.Revision = geometry.Revision;
        source.ListenerPosition = listener.Position;
        Assert.That(SoundOcclusionSystem.IsSourceCurrent(uid, listener, geometry, source, listener.Position, source.Position), Is.True);

        SoundOcclusionSystem.InvalidateGeometry(geometry);
        Assert.That(SoundOcclusionSystem.IsSourceCurrent(uid, listener, geometry, source, listener.Position, source.Position), Is.False);
        SoundOcclusionSystem.PrepareGeometry(geometry, listener.Cell);
        SoundOcclusionSystem.ResetPropagation(listener, geometry, listener.Cell);
        listener.LinkReady = true;
        Build(geometry, listener, Floor, (_, _, from, to) => Wall(from, to, false));
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 4f), Is.EqualTo(32f).Within(0.001f));
    }

    [Test]
    public void PropagationCannotUseSpaceAsAShortcut()
    {
        var (geometry, listener) = Create(new Vector2i(-1, 0));
        Build(geometry, listener, (_, cell) => cell.Y == 0 && (cell.X == -1 || cell.X == 1), Clear);
        var source = Source(listener, new Vector2i(1, 0), 64f);
        Assert.That(listener.Settled[source.Cell], Is.False);
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 2f), Is.EqualTo(64f));
    }

    [Test]
    public void EndpointChecksPreventThinWindowLeaksWithinOneCell()
    {
        var (geometry, listener) = Create(Vector2i.Zero);
        Build(geometry, listener, Floor, Clear);
        var source = Source(listener, Vector2i.Zero, 8f);
        source.LinkOcclusion = 8f;
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 0f), Is.EqualTo(8f));
    }

    [Test]
    public void GeometryAndQueueWorkRespectPerFrameBudgets()
    {
        var (geometry, listener) = Create(Vector2i.Zero);
        var traces = 0;
        float Trace(Entity<MapGridComponent> grid, AcousticGridComponent geometry, Vector2i from, Vector2i to) { traces++; return 0f; }
        var frames = 0;
        while (listener.Frontier.Count > 0 || listener.PendingNode >= 0)
        {
            var budget = SoundOcclusionSystem.GeometryRayBudget;
            var before = traces;
            var visits = SoundOcclusionSystem.AdvancePropagation(default, geometry, listener, Floor, Trace, ref budget,
                SoundOcclusionSystem.NodeBudgetPerFrame);
            Assert.That(traces - before, Is.LessThanOrEqualTo(SoundOcclusionSystem.GeometryRayBudget));
            Assert.That(visits, Is.LessThanOrEqualTo(SoundOcclusionSystem.NodeBudgetPerFrame));
            Assert.That(++frames, Is.LessThan(200));
        }

        Assert.That(frames, Is.GreaterThan(1));
        Assert.That(traces, Is.LessThanOrEqualTo(13 * 13 * 2));
    }

    [Test]
    public void OneHundredSourcesReuseGeometryAndDoNotAllocateWarmBuffers()
    {
        var (geometry, listener) = Create(Vector2i.Zero);
        Build(geometry, listener, Floor, Clear);
        var sources = new AcousticSourceComponent[100];
        for (var i = 0; i < sources.Length; i++)
            sources[i] = Source(listener, new Vector2i(i % 10 - 5, i / 10 - 5), 16f);

        // Warm both the solver and the source lookup before measuring managed allocations.
        for (var i = 0; i < 10; i++)
        {
            SoundOcclusionSystem.ResetPropagation(listener, geometry, Vector2i.Zero);
            Build(geometry, listener, Floor, Clear);
            foreach (var source in sources)
                SoundOcclusionSystem.ResolveOcclusion(listener, source, 1f);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var started = Stopwatch.GetTimestamp();
        var checksum = 0f;
        for (var frame = 0; frame < 100; frame++)
        {
            SoundOcclusionSystem.ResetPropagation(listener, geometry, Vector2i.Zero);
            listener.LinkReady = true;
            while (listener.Frontier.Count > 0 || listener.PendingNode >= 0)
            {
                var budget = SoundOcclusionSystem.GeometryRayBudget;
                SoundOcclusionSystem.AdvancePropagation(default, geometry, listener, Floor, Clear, ref budget,
                    SoundOcclusionSystem.NodeBudgetPerFrame);
            }
            foreach (var source in sources)
                checksum += SoundOcclusionSystem.ResolveOcclusion(listener, source, 1f);
        }
        var elapsed = Stopwatch.GetElapsedTime(started);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.Out.WriteLine($"100 cached sources x 100 field rebuilds: {elapsed.TotalMilliseconds:F2} ms; {allocated} managed bytes; checksum {checksum:F2}");
        Assert.That(allocated, Is.Zero);
    }

    [Test]
    public void NarrowOpposingWallsSelectTunnelReverb()
    {
        var (geometry, _) = Create(Vector2i.Zero);
        geometry.Edges[SoundOcclusionSystem.EdgeIndex(geometry, Vector2i.Zero, new Vector2i(1, 0))] = 16f;
        geometry.Edges[SoundOcclusionSystem.EdgeIndex(geometry, Vector2i.Zero, new Vector2i(-1, 0))] = 16f;
        Assert.That(SoundOcclusionSystem.GetEnvironment(geometry, Vector2i.Zero), Is.EqualTo(AcousticEnvironment.Tunnel));
    }

    [TestCase(1, 0, 1, 0, AcousticEnvironment.Tunnel)]
    [TestCase(0, 2, 0, 2, AcousticEnvironment.Tunnel)]
    [TestCase(1, 3, 3, 3, AcousticEnvironment.Tunnel)]
    [TestCase(2, 3, 3, 3, AcousticEnvironment.Room)]
    [TestCase(3, 3, 3, 3, AcousticEnvironment.Room)]
    [TestCase(8, 8, 8, 8, AcousticEnvironment.Room)]
    [TestCase(9, 9, 9, 9, AcousticEnvironment.Open)]
    [TestCase(3, 3, 3, 0, AcousticEnvironment.Open)]
    [TestCase(0, 0, 0, 0, AcousticEnvironment.Open)]
    public void EnvironmentClassificationPreservesWallDistances(int east, int north, int west, int south,
        AcousticEnvironment expected)
    {
        var (geometry, _) = Create(Vector2i.Zero);
        Array.Fill(geometry.Edges, 0f);
        SetEnvironmentWall(geometry, new Vector2i(1, 0), east);
        SetEnvironmentWall(geometry, new Vector2i(0, 1), north);
        SetEnvironmentWall(geometry, new Vector2i(-1, 0), west);
        SetEnvironmentWall(geometry, new Vector2i(0, -1), south);

        Assert.That(SoundOcclusionSystem.GetEnvironment(geometry, Vector2i.Zero), Is.EqualTo(expected));
    }

    [Test]
    public void UnknownEdgesStopEnvironmentSearch()
    {
        var (geometry, _) = Create(Vector2i.Zero);
        SetEnvironmentWall(geometry, new Vector2i(1, 0), 2);
        SetEnvironmentWall(geometry, new Vector2i(-1, 0), 2);

        Assert.That(SoundOcclusionSystem.GetEnvironment(geometry, Vector2i.Zero), Is.EqualTo(AcousticEnvironment.Open));
    }

    [Test]
    public void EnvironmentSearchHandlesCacheBoundaries()
    {
        var (geometry, _) = Create(Vector2i.Zero);
        Array.Fill(geometry.Edges, 0f);

        Assert.That(SoundOcclusionSystem.GetEnvironment(geometry, geometry.Origin), Is.EqualTo(AcousticEnvironment.Open));
    }

    [Test]
    public void EnvironmentSearchDoesNotAllocate()
    {
        var (geometry, _) = Create(Vector2i.Zero);
        Array.Fill(geometry.Edges, 0f);
        for (var i = 0; i < 10; i++)
            SoundOcclusionSystem.GetEnvironment(geometry, Vector2i.Zero);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = AcousticEnvironment.Open;
        for (var i = 0; i < 1000; i++)
            result = SoundOcclusionSystem.GetEnvironment(geometry, Vector2i.Zero);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(result, Is.EqualTo(AcousticEnvironment.Open));
        Assert.That(allocated, Is.Zero);
    }

    [Test]
    public void WeightedPropagationMatchesReferenceShortestPaths()
    {
        var (geometry, listener) = Create(Vector2i.Zero);
        Build(geometry, listener, Floor, WeightedEdge);
        var expected = new float[AcousticListenerComponent.CellCount];
        Array.Fill(expected, float.PositiveInfinity);
        expected[SoundOcclusionSystem.FieldIndex(listener, Vector2i.Zero)] = 0f;
        Vector2i[] directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

        // Independent relaxation solver: no priority queue or heap ordering.
        for (var iteration = 0; iteration < 13 * 13; iteration++)
        {
            var changed = false;
            for (var y = -6; y <= 6; y++)
            {
                for (var x = -6; x <= 6; x++)
                {
                    var cell = new Vector2i(x, y);
                    var current = SoundOcclusionSystem.FieldIndex(listener, cell);
                    foreach (var direction in directions)
                    {
                        var nextCell = cell + direction;
                        if (!Floor(default, nextCell))
                            continue;

                        var next = SoundOcclusionSystem.FieldIndex(listener, nextCell);
                        var cost = expected[current] + SoundOcclusionSystem.DistanceLoss +
                            WeightedEdge(default, geometry, cell, nextCell);
                        if (cost >= expected[next])
                            continue;

                        expected[next] = cost;
                        changed = true;
                    }
                }
            }

            if (!changed)
                break;
        }

        for (var y = -6; y <= 6; y++)
        {
            for (var x = -6; x <= 6; x++)
            {
                var cell = new Vector2i(x, y);
                var index = SoundOcclusionSystem.FieldIndex(listener, cell);
                Assert.That(listener.Settled[index], Is.True);
                Assert.That(listener.Costs[index], Is.EqualTo(expected[index]).Within(0.001f), $"Cell {cell}");
            }
        }
    }

    private static float WeightedEdge(Entity<MapGridComponent> grid, AcousticGridComponent geometry, Vector2i from, Vector2i to)
    {
        return (Math.Abs(from.X + to.X) * 3 + Math.Abs(from.Y + to.Y) * 7) % 11;
    }

    private static void SetEnvironmentWall(AcousticGridComponent geometry, Vector2i direction, int distance)
    {
        if (distance == 0)
            return;

        var cell = Vector2i.Zero;
        for (var step = 1; step < distance; step++)
            cell += direction;
        geometry.Edges[SoundOcclusionSystem.EdgeIndex(geometry, cell, cell + direction)] = 16f;
    }

    [Test]
    public void OneTileDetourKeepsNearbySoundAudible()
    {
        var (geometry, listener) = Create(new Vector2i(-2, 0));
        Build(geometry, listener, Floor, (_, _, from, to) => Wall(from, to, true));
        var source = Source(listener, new Vector2i(2, 0), 32f);
        var occlusion = SoundOcclusionSystem.ResolveOcclusion(listener, source, 4f);

        Assert.That(occlusion, Is.LessThan(0.5f));
        Assert.That(MathF.Exp(-occlusion), Is.GreaterThan(0.6f), "An open detour must not get a solid-wall low-pass filter.");
    }

    [Test]
    public void DoorInvalidationPreservesDistantCachedEdges()
    {
        var (geometry, _) = Create(Vector2i.Zero);
        Array.Fill(geometry.Edges, 0f);
        var revision = geometry.Revision;
        var nearby = SoundOcclusionSystem.EdgeIndex(geometry, Vector2i.Zero, new Vector2i(1, 0));
        var distant = SoundOcclusionSystem.EdgeIndex(geometry, new Vector2i(10, 10), new Vector2i(11, 10));

        SoundOcclusionSystem.InvalidateGeometry(geometry, new Box2(-0.01f, -0.01f, 1.01f, 1.01f));
        SoundOcclusionSystem.PrepareGeometry(geometry, Vector2i.Zero);

        Assert.That(geometry.Revision, Is.EqualTo(revision + 1));
        Assert.That(float.IsNaN(geometry.Edges[nearby]), Is.True);
        Assert.That(geometry.Edges[distant], Is.EqualTo(0f));
    }

    [Test]
    public void EmitterNeighbourLinkExcludesOwnBarrierButNotOtherBarriers()
    {
        var (geometry, listener) = Create(Vector2i.Zero);
        Build(geometry, listener, Floor, Clear);
        var source = Source(listener, new Vector2i(3, 0), 32f);
        listener.Costs[source.Cell] += 8f;
        source.NeighbourLinkCount = 1;
        source.NeighbourLinks[0] = (SoundOcclusionSystem.FieldIndex(listener, new Vector2i(2, 0)), 0f, 1f);

        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 3f), Is.EqualTo(0f).Within(0.001f));
        source.NeighbourLinks[0].Occlusion = 16f;
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 3f), Is.EqualTo(8f).Within(0.001f));
    }

    private static float Wall(Vector2i from, Vector2i to, bool open)
    {
        var crosses = from.X < 0 && to.X >= 0 || to.X < 0 && from.X >= 0;
        return crosses && (!open || from.Y != 2) ? 32f : 0f;
    }

    private static (AcousticGridComponent, AcousticListenerComponent) Create(Vector2i cell)
    {
        var geometry = new AcousticGridComponent();
        var listener = new AcousticListenerComponent();
        SoundOcclusionSystem.PrepareGeometry(geometry, cell);
        SoundOcclusionSystem.ResetPropagation(listener, geometry, cell);
        listener.LocalPosition = (Vector2) cell + new Vector2(0.5f);
        listener.Position = new MapCoordinates(listener.LocalPosition, new MapId(1));
        listener.LinkReady = true;
        return (geometry, listener);
    }

    private static AcousticSourceComponent Source(AcousticListenerComponent listener, Vector2i cell, float direct)
    {
        return new AcousticSourceComponent
        {
            Cell = SoundOcclusionSystem.FieldIndex(listener, cell),
            DirectOcclusion = direct,
            Position = new MapCoordinates((Vector2) cell + new Vector2(0.5f), listener.Position.MapId),
        };
    }

    private static void Build(AcousticGridComponent geometry, AcousticListenerComponent listener,
        Func<Entity<MapGridComponent>, Vector2i, bool> floor,
        Func<Entity<MapGridComponent>, AcousticGridComponent, Vector2i, Vector2i, float> trace)
    {
        var frames = 0;
        while (listener.Frontier.Count > 0 || listener.PendingNode >= 0)
        {
            var budget = SoundOcclusionSystem.GeometryRayBudget;
            SoundOcclusionSystem.AdvancePropagation(default, geometry, listener, floor, trace, ref budget,
                SoundOcclusionSystem.NodeBudgetPerFrame);
            Assert.That(++frames, Is.LessThan(200));
        }
    }
}
