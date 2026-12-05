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
        Assert.That(SoundOcclusionSystem.ResolveOcclusion(listener, source, 4f), Is.EqualTo(2.8f).Within(0.001f));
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
