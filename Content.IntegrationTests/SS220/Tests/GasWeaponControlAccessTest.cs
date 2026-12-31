// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.IntegrationTests.Fixtures;
using Content.Shared.SS220.DnaLock;
using Content.Shared.SS220.DnaLock.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.SS220.Tests;

public sealed class GasWeaponControlAccessTest : GameTest
{
    [Test]
    public async Task WorldControlAccessMatchesInterfaceLock()
    {
        var pair = Pair;
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.ResolveDependency<IEntityManager>();
            var systems = server.ResolveDependency<IEntitySystemManager>();
            var locks = systems.GetEntitySystem<DnaLockSystem>();

            var owner = entities.SpawnEntity("MobHuman", map.MapCoords);
            var stranger = entities.SpawnEntity("MobHuman", map.MapCoords);
            var item = entities.SpawnEntity(null, map.MapCoords);
            var comp = entities.EnsureComponent<DnaLockableComponent>(item);

            Assert.That(locks.TryGetDna(owner, out var dna), Is.True);
            comp.AllowedDna.Add(dna!);
            locks.SetLockActive((item, comp), true);
            Assert.That(locks.CanUseInterface(item, owner), Is.True);
            Assert.That(locks.CanUseInterface(item, stranger), Is.False);

            comp.BlockedActions = DnaLockBlockedActions.StorageOpen;
            Assert.That(locks.CanUseInterface(item, stranger), Is.True);
        });
    }
}
