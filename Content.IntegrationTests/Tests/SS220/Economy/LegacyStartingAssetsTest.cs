// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.SS220.Banking.Systems;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.SS220.Economy;

[TestFixture]
[TestOf(typeof(StationBankSystem))]
public sealed class LegacyStartingAssetsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task LegacyCashAndBankOpeningAssetsAreMutuallyExclusive()
    {
        var server = Pair.Server;
        var entities = server.EntMan;
        var map = await Pair.CreateTestMap();
        var players = server.ResolveDependency<ISharedPlayerManager>();
        var minds = server.System<SharedMindSystem>();
        var roles = server.System<SharedRoleSystem>();
        var bank = server.System<StationBankSystem>();
        await server.AddDummySession("LegacyEmployee");
        await server.AddDummySession("BankEmployee");
        await server.AddDummySession("OutageEmployee");
        var legacyPlayer = players.Sessions.Single(session => session.Name == "LegacyEmployee");
        var bankPlayer = players.Sessions.Single(session => session.Name == "BankEmployee");
        var outagePlayer = players.Sessions.Single(session => session.Name == "OutageEmployee");
        EntityUid originalMind = default;
        EntityUid bankServer = default;

        EntityUid SpawnEmployee(ICommonSession player, string job)
        {
            var mob = entities.SpawnEntity("MobHuman", map.GridCoords);
            var mind = minds.CreateMind(player.UserId);
            roles.MindAddJobRole(mind, jobPrototype: job);
            minds.TransferTo(mind, mob);
            var ev = new PlayerSpawnCompleteEvent(mob, player, job, true, true, 1, map.MapUid,
                new HumanoidCharacterProfile());
            entities.EventBus.RaiseEvent(EventSource.Local, ev);
            return mind.Owner;
        }

        int CashOnMap()
        {
            var total = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var stack, out var transform))
            {
                if (transform.MapID == map.MapId && stack.StackTypeId.Id == "Credit")
                    total += stack.Count;
            }

            return total;
        }

        await server.WaitAssertion(() =>
        {
            entities.EnsureComponent<StationDataComponent>(map.MapUid);
            server.System<StationSystem>().AddGridToStation(map.MapUid, map.GridCoords.EntityId);
            originalMind = SpawnEmployee(legacyPlayer, "StationEngineer");
            Assert.That(CashOnMap(), Is.EqualTo(500));
            Assert.That(bank.DescribeBankingStation(map.MapUid), Does.Contain("Opening assets: remaining=50000"));

            bankServer = entities.SpawnEntity("BankServer", map.GridCoords);
            entities.GetComponent<ApcPowerReceiverComponent>(bankServer).NeedsPower = false;
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(bank.IsOnline(map.MapUid), Is.True);

            // A new mind of the same player must not receive opening capital again.
            minds.SetUserId(originalMind, null);
            SpawnEmployee(legacyPlayer, "StationEngineer");
            Assert.That(CashOnMap(), Is.EqualTo(500));
            Assert.That(bank.DescribeBankingStation(map.MapUid), Does.Contain("Opening assets: remaining=50000"));

            SpawnEmployee(bankPlayer, "StationEngineer");
            Assert.That(CashOnMap(), Is.EqualTo(500));
            Assert.That(bank.DescribeBankingStation(map.MapUid), Does.Not.Contain("Opening assets: remaining=50000"));

            entities.DeleteEntity(bankServer);
            Assert.That(bank.IsOnline(map.MapUid), Is.False);
            SpawnEmployee(outagePlayer, "StationEngineer");
            Assert.That(CashOnMap(), Is.EqualTo(500), "An established bank outage must not issue legacy cash.");
            server.System<SharedMapSystem>().DeleteMap(map.MapId);
        });
    }
}
