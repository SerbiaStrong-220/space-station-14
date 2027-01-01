// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.SS220.SponsorGifts.Components;
using Content.Shared.Destructible;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.SS220.Discord;
using Content.Shared.SS220.Shlepovend;
using Content.Shared.SS220.SingleUsePackage.Components;
using Content.Shared.SS220.SingleUsePackage.Systems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.SS220.SingleUsePackage;

/// <summary>Checks the lifetime of every concrete package through existing Openable and container APIs.</summary>
[TestOf(typeof(SingleUsePackageSystem))]
public sealed class SingleUsePackageSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static PoolSettings ConnectedSettings => new() { Connected = true };

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestPackageItem220
  components:
  - type: Item
    size: Tiny

- type: entity
  id: TestPackageStack220
  parent: TestPackageItem220
  components:
  - type: Stack
    stackType: Steel
    count: 1

- type: entity
  id: TestPackageNonItem220

- type: entity
  id: TestPackageEmpty220
  components:
  - type: Item
  - type: SingleUsePackage
  - type: Openable
    closeable: false
    openOnActivate: true
    sound: null
  - type: Appearance

- type: entity
  id: TestPackageSingle220
  parent: TestPackageEmpty220
  components:
  - type: SingleUsePackage
    contents:
    - TestPackageItem220

- type: entity
  id: TestPackageMultiple220
  parent: TestPackageEmpty220
  components:
  - type: SingleUsePackage
    contents:
    - TestPackageItem220
    - TestPackageStack220
    - TestPackageStack220
""";

    [Test]
    public async Task AllPackagePrototypesReleaseOriginalContentsOnceAndKeepTheirIdentity()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var openable = SEntMan.System<OpenableSystem>();
            var prototypes = Pair.GetPrototypesWithComponent<SingleUsePackageComponent>(ignoreTestPrototypes: false);
            Assert.That(prototypes, Is.Not.Empty);

            var paidRewards = Server.ResolveDependency<IPrototypeManager>()
                .EnumeratePrototypes<ShlepaRewardGroupPrototype>()
                .Where(group => group.RequiredRole >= SponsorTier.Shlopa &&
                    group.RequiredRole <= SponsorTier.CriticalMassShlopa)
                .SelectMany(group => group.Rewards.Keys)
                .ToHashSet();

            foreach (var (prototype, _) in prototypes)
            {
                var box = SEntMan.SpawnEntity(prototype.ID, map.GridCoords);
                var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
                var initialTransform = SEntMan.GetComponent<TransformComponent>(box).Coordinates;
                var initialPrototype = SEntMan.GetComponent<MetaDataComponent>(box).EntityPrototype;
                var items = package.Container.ContainedEntities.ToArray();
                var initialStackCounts = new Dictionary<EntityUid, int>();
                foreach (var item in items)
                {
                    if (SEntMan.TryGetComponent<StackComponent>(item, out var initialStack))
                        initialStackCounts.Add(item, initialStack.Count);
                }

                var count = CountGameplayEntities();
                Assert.That(SEntMan.HasComponent<StorageComponent>(box), Is.False, prototype.ID);
                Assert.That(package.Filled, Is.True, prototype.ID);
                Assert.That(package.Released, Is.False);
                Assert.That(items.Select(x => SEntMan.GetComponent<MetaDataComponent>(x).EntityPrototype!.ID),
                    Is.EquivalentTo(package.Contents.Select(x => x.Id)), prototype.ID);
                Assert.That(package.InitializingItem, Is.Null);

                if (SEntMan.TryGetComponent<SponsorGiftComponent>(box, out var gift))
                {
                    Assert.That(items, Has.Length.EqualTo(1), prototype.ID);
                    var reward = package.Contents.Single();
                    Assert.That(paidRewards, Does.Contain(reward), prototype.ID);
                    Assert.That(gift.ExcludedRewards, Does.Not.Contain(reward), prototype.ID);
                }

                foreach (var item in items)
                    Assert.That(containers.Remove(item, package.Container), Is.False, "Cannot extract a sealed reward.");

                var probe = SEntMan.SpawnEntity("TestPackageItem220", map.GridCoords);
                Assert.That(containers.Insert(probe, package.Container), Is.False);
                var init = new MapInitEvent();
                SEntMan.EventBus.RaiseLocalEvent(box, init);
                Assert.That(package.Container.ContainedEntities, Is.EquivalentTo(items));
                Assert.That(openable.TryOpen(box), Is.True, prototype.ID);
                Assert.That(package.Released, Is.True);
                Assert.That(package.Container.ContainedEntities, Is.Empty);
                Assert.That(SEntMan.Deleted(box), Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(box), Is.False);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(box).EntityPrototype, Is.SameAs(initialPrototype));
                Assert.That(SEntMan.GetComponent<TransformComponent>(box).Coordinates, Is.EqualTo(initialTransform));
                Assert.That(CountGameplayEntities(), Is.EqualTo(count + 1), "Opening must not replace the package or its rewards.");
                foreach (var item in items)
                {
                    Assert.That(SEntMan.Deleted(item), Is.False);
                    Assert.That(containers.IsEntityInContainer(item), Is.False);
                    Assert.That(containers.Insert(item, package.Container), Is.False);
                    if (SEntMan.TryGetComponent<StackComponent>(item, out var stack))
                        Assert.That(stack.Count, Is.EqualTo(initialStackCounts[item]), "Separate initial stacks must not merge.");
                }

                Assert.That(openable.TryOpen(box), Is.False);
                Assert.That(openable.TryClose(box), Is.False);
                var duplicate = new OpenableOpenedEvent();
                SEntMan.EventBus.RaiseLocalEvent(box, ref duplicate);
                SEntMan.EventBus.RaiseLocalEvent(box, init);
                Assert.That(CountGameplayEntities(), Is.EqualTo(count + 1));
                Assert.That(containers.Insert(probe, package.Container), Is.False);
                Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(box,
                    OpenableVisuals.Opened, out var shownOpen), Is.True);
                Assert.That(shownOpen, Is.True);

                // Even forcing Openable closed cannot create a second delivery.
                openable.SetOpen(box, false);
                Assert.That(openable.TryOpen(box), Is.False);
                Assert.That(package.Container.ContainedEntities, Is.Empty);
                SEntMan.DeleteEntity(probe);
                foreach (var item in items)
                    SEntMan.DeleteEntity(item);
                SEntMan.DeleteEntity(box);
            }
        });
    }

    /// <summary>Checks authoritative container transfers and package identity on both sides of a connection.</summary>
    [PairConfig(nameof(ConnectedSettings))]
    [TestCase(false)]
    [TestCase(true)]
    public async Task UseInHandKeepsTheBoxAndPicksUpOrDropsTheOriginalReward(bool fullHands)
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid box = default;
        NetEntity netUser = default;
        NetEntity netBox = default;
        NetEntity netReward = default;
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            user = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<EyeComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession, user);
            var handsComp = SEntMan.AddComponent<HandsComponent>(user);
            hands.AddHand((user, handsComp), "left", HandLocation.Left);
            hands.AddHand((user, handsComp), "right", HandLocation.Right);
            box = SEntMan.SpawnEntity("TestPackageSingle220", map.GridCoords);
            var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
            var reward = package.Container.ContainedEntities.Single();
            netUser = SEntMan.GetNetEntity(user);
            netBox = SEntMan.GetNetEntity(box);
            netReward = SEntMan.GetNetEntity(reward);
            Assert.That(hands.TryPickupAnyHand(user, box), Is.True);
            if (fullHands)
            {
                var held = SEntMan.SpawnEntity("TestPackageItem220", map.GridCoords);
                Assert.That(hands.TryPickupAnyHand(user, held), Is.True);
            }
        });

        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var package = CEntMan.GetComponent<SingleUsePackageComponent>(CEntMan.GetEntity(netBox));
            Assert.That(package.Container.ContainedEntities, Does.Contain(CEntMan.GetEntity(netReward)));
            Assert.That(package.Released, Is.False);
        });

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
            var reward = SEntMan.GetEntity(netReward);
            var use = new UseInHandEvent(user);
            SEntMan.EventBus.RaiseLocalEvent(box, use);
            Assert.That(use.Handled, Is.True);
            Assert.That(package.Released, Is.True);
            Assert.That(SEntMan.Deleted(box), Is.False);
            Assert.That(containers.TryGetContainingContainer(box, out var boxContainer), Is.True);
            Assert.That(boxContainer!.Owner, Is.EqualTo(user));
            Assert.That(containers.IsEntityInContainer(reward), Is.EqualTo(!fullHands));
            if (!fullHands)
            {
                Assert.That(containers.TryGetContainingContainer(reward, out var rewardContainer), Is.True);
                Assert.That(rewardContainer!.Owner, Is.EqualTo(user));
            }
            else
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(reward).GridUid, Is.EqualTo(map.Grid.Owner));
            }

            var count = CountGameplayEntities();
            SEntMan.EventBus.RaiseLocalEvent(box, new UseInHandEvent(user));
            Assert.That(CountGameplayEntities(), Is.EqualTo(count));
            Assert.That(package.Container.ContainedEntities, Is.Empty);
        });

        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var clientBox = CEntMan.GetEntity(netBox);
            var reward = CEntMan.GetEntity(netReward);
            var package = CEntMan.GetComponent<SingleUsePackageComponent>(clientBox);
            var containers = CEntMan.System<SharedContainerSystem>();
            Assert.That(package.Released, Is.True);
            Assert.That(package.Container.ContainedEntities, Is.Empty);
            Assert.That(CEntMan.Deleted(clientBox), Is.False);
            Assert.That(CEntMan.GetComponent<OpenableComponent>(clientBox).Opened, Is.True);
            Assert.That(containers.TryGetContainingContainer(clientBox, out var boxContainer), Is.True);
            Assert.That(boxContainer!.Owner, Is.EqualTo(CEntMan.GetEntity(netUser)));
            Assert.That(containers.Insert(reward, package.Container), Is.False);
            Assert.That(containers.IsEntityInContainer(reward), Is.EqualTo(!fullHands));
            if (!fullHands)
            {
                Assert.That(containers.TryGetContainingContainer(reward, out var rewardContainer), Is.True);
                Assert.That(rewardContainer!.Owner, Is.EqualTo(CEntMan.GetEntity(netUser)));
            }
            else
            {
                Assert.That(CEntMan.GetComponent<TransformComponent>(reward).GridUid,
                    Is.EqualTo(CEntMan.GetComponent<TransformComponent>(clientBox).GridUid));
            }
        });
    }

    [Test]
    public async Task ActivationInWorldOpensTheSamePackageWithoutHands()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnEntity(null, map.GridCoords);
            var box = SEntMan.SpawnEntity("TestPackageSingle220", map.GridCoords);
            var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
            var reward = package.Container.ContainedEntities.Single();
            var activate = new ActivateInWorldEvent(user, box, true);
            SEntMan.EventBus.RaiseLocalEvent(box, activate);
            Assert.That(activate.Handled, Is.True);
            Assert.That(package.Released, Is.True);
            Assert.That(SEntMan.Deleted(box), Is.False);
            Assert.That(SEntMan.Deleted(reward), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(box).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(SEntMan.GetComponent<TransformComponent>(reward).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(reward), Is.False);
        });
    }

    [Test]
    public async Task InvalidInitialContentsRollBackAndCannotBeOpenedOrRefilledByUsers()
    {
        var map = await Pair.CreateTestMap(false);
        await Server.WaitAssertion(() =>
        {
            var box = SEntMan.SpawnEntity("TestPackageEmpty220", map.GridCoords);
            var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
            var openable = SEntMan.System<OpenableSystem>();
            var containers = SEntMan.System<SharedContainerSystem>();
            var probe = SEntMan.SpawnEntity("TestPackageItem220", map.GridCoords);
            Assert.That(containers.Insert(probe, package.Container), Is.False);
            Assert.That(openable.TryOpen(box), Is.False);
            package.Contents = ["TestPackageItem220", "TestPackageNonItem220"];
            var initialEntities = SEntMan.GetEntities().ToHashSet();
            var errors = 0;
            Func<string, LogEvent, bool> expectedLog = (sawmill, message) =>
            {
                if (sawmill != "system.single_use_package" || message.Exception != null ||
                    !message.RenderMessage().StartsWith("Could not initialize single-use package ", StringComparison.Ordinal))
                    return false;

                errors++;
                return true;
            };
            Pair.ServerLogHandler.JudgeLog += expectedLog;
            try
            {
                SEntMan.EventBus.RaiseLocalEvent(box, new MapInitEvent());
            }
            finally
            {
                Pair.ServerLogHandler.JudgeLog -= expectedLog;
            }

            Assert.That(errors, Is.EqualTo(1));
            Assert.That(package.Filled, Is.False);
            Assert.That(package.InitializingItem, Is.Null);
            Assert.That(package.Container.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.GetEntities(), Is.EquivalentTo(initialEntities));
            Assert.That(openable.TryOpen(box), Is.False);
            package.Contents = ["TestPackageItem220"];
            SEntMan.EventBus.RaiseLocalEvent(box, new MapInitEvent());
            Assert.That(package.Filled, Is.True);
            Assert.That(openable.TryOpen(box), Is.True);
            Assert.That(package.Released, Is.True);
        });
    }

    private int CountGameplayEntities()
    {
        return SEntMan.GetEntities().Count(uid => !SEntMan.HasComponent<AudioComponent>(uid));
    }

    [Test]
    public async Task OtherContainersRemainIndependentAndDestructionReleasesContents()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var box = SEntMan.SpawnEntity("TestPackageSingle220", map.GridCoords);
            var package = SEntMan.GetComponent<SingleUsePackageComponent>(box);
            var reward = package.Container.ContainedEntities.Single();
            var other = containers.EnsureContainer<Container>(box, "other");
            var probe = SEntMan.SpawnEntity("TestPackageItem220", map.GridCoords);
            Assert.That(containers.Insert(probe, other), Is.True);
            Assert.That(containers.Remove(probe, other), Is.True);
            Assert.That(package.Released, Is.False);
            var destroyed = new DestructionEventArgs();
            SEntMan.EventBus.RaiseLocalEvent(box, destroyed);
            Assert.That(package.Released, Is.True);
            Assert.That(package.Container.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.Deleted(reward), Is.False);
            Assert.That(containers.IsEntityInContainer(reward), Is.False);
            Assert.That(containers.Insert(reward, package.Container), Is.False);
        });
    }
}
