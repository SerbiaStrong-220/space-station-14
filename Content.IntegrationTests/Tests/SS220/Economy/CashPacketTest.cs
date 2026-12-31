// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.SS220.Banking.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.SS220.SingleUsePackage.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.SS220.Economy;

[TestFixture]
public sealed class CashPacketTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: TestMaxSmugglerCashCase
  parent: BriefcaseSmugglerCash
  components:
  - type: EntityTableContainerFill
    containers:
      storagebase:
        id: CashPacket5000
        amount: 11

- type: entity
  id: TestUnanchoredCashPacketCase
  parent: BriefcaseBrown
  components:
  - type: EntityTableContainerFill
    containers:
      storagebase:
        id: CashPacket5000
";

    [TestCase("CashPacket2500", 2500, 3)]
    [TestCase("CashPacket5000", 5000, 5)]
    [TestCase("CashPacket10000", 10000, 10)]
    public async Task CashPacketReleasesExactPhysicalValueOnlyOnce(string prototype, int amount, int expectedStacks)
    {
        var server = Pair.Server;
        var entities = server.EntMan;
        var map = await Pair.CreateTestMap();
        var openable = server.System<OpenableSystem>();
        await server.WaitAssertion(() =>
        {
            var packet = entities.SpawnEntity(prototype, map.GridCoords);
            var component = entities.GetComponent<SingleUsePackageComponent>(packet);
            var original = component.Container.ContainedEntities.ToArray();
            Assert.That(original, Has.Length.EqualTo(expectedStacks));
            Assert.That(original.Sum(uid => entities.GetComponent<StackComponent>(uid).Count), Is.EqualTo(amount));

            Assert.That(openable.TryOpen(packet), Is.True);
            Assert.That(component.Container.ContainedEntities, Is.Empty);
            Assert.That(openable.TryOpen(packet), Is.False);
            foreach (var uid in original)
            {
                var stack = entities.GetComponent<StackComponent>(uid);
                Assert.That(stack.StackTypeId.Id, Is.EqualTo("Credit"));
                Assert.That(stack.Count, Is.InRange(1, 1000));
                Assert.That(entities.GetComponent<TransformComponent>(uid).ParentUid, Is.Not.EqualTo(packet));
            }

            var count = 0;
            var stacks = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var stack, out var transform))
            {
                if (transform.MapID != map.MapId)
                    continue;

                count += stack.Count;
                stacks++;
            }

            Assert.That(count, Is.EqualTo(amount));
            Assert.That(stacks, Is.EqualTo(expectedStacks));
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MaximumSmugglerCaseContainsAllCashAndDeletesWithoutLeaks(bool deferred)
    {
        var server = Pair.Server;
        var entities = server.EntMan;
        var map = await Pair.CreateTestMap();
        var created = new List<EntityUid>();
        EntityUid briefcase = default;

        await server.WaitAssertion(() =>
        {
            briefcase = entities.SpawnEntity("TestMaxSmugglerCashCase", map.GridCoords);
            var packets = entities.GetComponent<StorageComponent>(briefcase).Container.ContainedEntities;
            Assert.That(packets, Has.Count.EqualTo(11));

            var total = 0;
            var stacks = 0;
            foreach (var packet in packets)
            {
                created.Add(packet);
                var package = entities.GetComponent<SingleUsePackageComponent>(packet);
                Assert.That(package.Container.ContainedEntities, Has.Count.EqualTo(5));
                foreach (var cash in package.Container.ContainedEntities)
                {
                    created.Add(cash);
                    var stack = entities.GetComponent<StackComponent>(cash);
                    Assert.That(stack.StackTypeId.Id, Is.EqualTo("Credit"));
                    Assert.That(stack.Count, Is.EqualTo(1000));
                    Assert.That(entities.GetComponent<TransformComponent>(cash).ParentUid, Is.EqualTo(packet));
                    total += stack.Count;
                    stacks++;
                }
            }

            Assert.That(total, Is.EqualTo(55000));
            Assert.That(stacks, Is.EqualTo(55));
            if (!deferred)
                entities.DeleteEntity(briefcase);
        });

        await Pair.RunTicksSync(3);
        if (deferred)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.GetComponent<StorageComponent>(briefcase).Container.ContainedEntities,
                    Has.Count.EqualTo(11));
                var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var _, out var transform))
                {
                    if (transform.MapID == map.MapId)
                        Assert.That(created, Does.Contain(uid));
                }

                entities.DeleteEntity(briefcase);
            });
        }

        await Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in created)
                Assert.That(entities.EntityExists(uid), Is.False);

            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var _, out var transform))
                Assert.That(transform.MapID, Is.Not.EqualTo(map.MapId));

            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
    }

    [Test]
    public async Task InstalledBankPreventsSellingCashHiddenInPacketAndCase()
    {
        var server = Pair.Server;
        var entities = server.EntMan;
        var map = await Pair.CreateTestMap();
        EntityUid briefcase = default;
        EntityUid normalGoods = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitAssertion(() =>
        {
            entities.EnsureComponent<StationDataComponent>(map.MapUid);
            entities.EnsureComponent<StationBankAccountComponent>(map.MapUid);
            server.System<StationSystem>().AddGridToStation(map.MapUid, map.GridCoords.EntityId);
            var bankServer = entities.SpawnEntity("BankServer", map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(bankServer).NeedsPower = false;
            entities.SpawnEntity("CargoPalletSell", map.GridCoords);
            console = entities.SpawnEntity("ComputerPalletConsole", map.GridCoords);
            briefcase = entities.SpawnEntity("TestUnanchoredCashPacketCase", map.GridCoords);
            normalGoods = entities.SpawnEntity("SheetSteel1", map.GridCoords);
            actor = entities.SpawnEntity("MobHuman", map.GridCoords);
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<StationBankSystem>().IsOnline(map.MapUid), Is.True);
            entities.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = actor });

            Assert.That(entities.EntityExists(normalGoods), Is.False, "The pallet must actually complete a sale.");
            Assert.That(entities.EntityExists(briefcase), Is.True, "Nested physical cash must block selling the case.");
            var packets = entities.GetComponent<StorageComponent>(briefcase).Container.ContainedEntities;
            Assert.That(packets, Has.Count.EqualTo(1));
            Assert.That(entities.GetComponent<SingleUsePackageComponent>(packets.Single()).Container.ContainedEntities,
                Has.Count.EqualTo(5));
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
    }
}
