// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.SS220.Economy.CashStacks;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.SS220.Economy;

[TestFixture]
[TestOf(typeof(CashStackSystem))]
public sealed class CashStackNormalizationTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: TestLegacyFakeCash
  parent: SpaceCashFake
  components:
  - type: Stack
    count: 2500

- type: entity
  id: TestLegacyCashCase
  parent: BriefcaseBrown
  components:
  - type: EntityTableContainerFill
    containers:
      storagebase:
        id: SpaceCash2500
";

    [TestCase("SpaceCash2500", "Credit", 2500, 3)]
    [TestCase("SpaceCash5000", "Credit", 5000, 5)]
    [TestCase("SpaceCash10000", "Credit", 10000, 10)]
    [TestCase("TestLegacyFakeCash", "FakeCredit", 2500, 3)]
    public async Task SplitConservesAmountAndType(string prototype, string stackType, int expectedAmount, int expectedStacks)
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        EntityUid source = default;
        var created = new List<EntityUid>();
        await server.WaitAssertion(() => source = entities.SpawnEntity(prototype, map.GridCoords));
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var count = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var stack, out var transform))
            {
                if (transform.MapID != map.MapId)
                    continue;

                Assert.That(stack.StackTypeId.Id, Is.EqualTo(stackType));
                Assert.That(stack.Count, Is.InRange(1, 1000));
                count += stack.Count;
                created.Add(uid);
            }

            Assert.That(count, Is.EqualTo(expectedAmount));
            Assert.That(created, Has.Count.EqualTo(expectedStacks));
            Assert.That(created, Does.Contain(source));

            // Normalized stacks are independent cash, not children of the original stack.
            entities.DeleteEntity(source);
        });
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var count = 0;
            foreach (var uid in created)
            {
                if (uid == source)
                    continue;

                Assert.That(entities.EntityExists(uid), Is.True);
                count += entities.GetComponent<StackComponent>(uid).Count;
            }

            Assert.That(count, Is.EqualTo(expectedAmount - 1000));
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in created)
                Assert.That(entities.EntityExists(uid), Is.False);
        });
    }

    [TestCase("SpaceCash2500", false)]
    [TestCase("SpaceCash2500", true)]
    [TestCase("BriefcaseSmugglerCash", false)]
    [TestCase("BriefcaseSmugglerCash", true)]
    public async Task DeletedSourceDoesNotMaterializeCash(string prototype, bool deferred)
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() =>
        {
            var source = entities.SpawnEntity(prototype, map.GridCoords);
            if (deferred)
                entities.QueueDeleteEntity(source);
            else
                entities.DeleteEntity(source);
        });
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var _, out var transform))
                Assert.That(transform.MapID, Is.Not.EqualTo(map.MapId));

            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
    }

    [Test]
    public async Task NestedCashFollowsContainerAcrossNullspace()
    {
        var server = Pair.Server;
        var sourceMap = await Pair.CreateTestMap();
        var targetMap = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transformSystem = server.System<SharedTransformSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        EntityUid briefcase = default;

        await server.WaitAssertion(() =>
        {
            briefcase = entities.SpawnEntity("TestLegacyCashCase", sourceMap.GridCoords);
            transformSystem.DetachEntity(briefcase);
            mapSystem.DeleteMap(sourceMap.MapId);
        });
        // The original overflow event runs while the live stack is still nested in nullspace.
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() => transformSystem.SetCoordinates(briefcase, targetMap.GridCoords));
        await Pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var total = 0;
            var stacks = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var stack, out var transform))
            {
                if (transform.MapID != targetMap.MapId)
                    continue;

                Assert.That(transform.ParentUid, Is.EqualTo(briefcase));
                Assert.That(stack.StackTypeId.Id, Is.EqualTo("Credit"));
                Assert.That(stack.Count, Is.InRange(1, 1000));
                total += stack.Count;
                stacks++;
            }

            Assert.That(total, Is.EqualTo(2500));
            Assert.That(stacks, Is.EqualTo(3));
            mapSystem.DeleteMap(targetMap.MapId);
        });
    }

    [Test]
    public async Task UnloadedMapDoesNotMaterializeCash()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() =>
        {
            entities.SpawnEntity("SpaceCash2500", map.GridCoords);
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var _, out var transform))
                Assert.That(transform.MapID, Is.Not.EqualTo(map.MapId));
        });
    }
}
