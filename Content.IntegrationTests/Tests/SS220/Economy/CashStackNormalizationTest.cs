// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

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
";

    [TestCase("SpaceCash2500", "Credit")]
    [TestCase("TestLegacyFakeCash", "FakeCredit")]
    public async Task SplitConservesAmountAndType(string prototype, string stackType)
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() => entities.SpawnEntity(prototype, map.GridCoords));
        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var count = 0;
            var stacks = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var stack, out var transform))
            {
                if (transform.MapID != map.MapId)
                    continue;

                Assert.That(stack.StackTypeId.Id, Is.EqualTo(stackType));
                Assert.That(stack.Count, Is.InRange(1, 1000));
                count += stack.Count;
                stacks++;
            }

            Assert.That(count, Is.EqualTo(2500));
            Assert.That(stacks, Is.EqualTo(3));
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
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
