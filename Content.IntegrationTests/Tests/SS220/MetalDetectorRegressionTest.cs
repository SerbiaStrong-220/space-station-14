// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.SS220.MetalDetector;
using Content.Shared.Electrocution;
using Content.Shared.Emag.Systems;
using Content.Shared.Power;
using Content.Shared.Rotatable;
using Content.Shared.SS220.MetalDetector;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.SS220;

[TestFixture]
[TestOf(typeof(MetalDetectorSystem))]
public sealed class MetalDetectorRegressionTest : GameTest
{
    [Test]
    public async Task PausePreservesDeadlines()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var maps = entities.System<SharedMapSystem>();
        var appearance = entities.System<SharedAppearanceSystem>();
        EntityUid gate = default;
        var interval = TimeSpan.FromSeconds(0.25);

        await server.WaitAssertion(() =>
        {
            gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            Assert.That(entities.GetComponent<RotatableComponent>(gate).RotateWhileAnchored, Is.False);
            Assert.That(detector.EmergencyGlowDuration, Is.EqualTo(TimeSpan.FromSeconds(5)));
            detector.EmergencyGlowDuration = interval * 2;
            entities.GetComponent<ApcPowerReceiverComponent>(gate).Powered = false;
            var lost = new PowerChangedEvent(false, 0f);
            entities.EventBus.RaiseLocalEvent(gate, ref lost);
            detector.PowerLostAt = timing.CurTime - interval;
            detector.ReactionEndsAt = timing.CurTime + interval;
            detector.NextFeedback = timing.CurTime + interval;
            detector.NextGreeting = timing.CurTime + interval;
            detector.NextNoAccessPopup = timing.CurTime + interval;
            maps.SetPaused(map.MapId, true);
        });

        await server.WaitRunTicks(timing.TickRate);
        await server.WaitAssertion(() =>
        {
            maps.SetPaused(map.MapId, false);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            var now = timing.CurTime;
            Assert.That(detector.PowerLostAt, Is.EqualTo(now - interval));
            Assert.That(detector.ReactionEndsAt, Is.EqualTo(now + interval));
            Assert.That(detector.NextFeedback, Is.EqualTo(now + interval));
            Assert.That(detector.NextGreeting, Is.EqualTo(now + interval));
            Assert.That(detector.NextNoAccessPopup, Is.EqualTo(now + interval));
            Assert.That(GetState(), Is.EqualTo(MetalDetectorVisualState.NoPower));
        });

        await server.WaitRunTicks(timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(GetState(), Is.EqualTo(MetalDetectorVisualState.Off));
            Assert.That(entities.HasComponent<MetalDetectorPendingVisualComponent>(gate), Is.False);
            maps.SetPaused(map.MapId, true);
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            maps.SetPaused(map.MapId, false);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            Assert.That(detector.ReactionEndsAt, Is.EqualTo(TimeSpan.Zero));
            Assert.That(detector.PowerLostAt, Is.Null);
        });

        MetalDetectorVisualState GetState()
        {
            Assert.That(appearance.TryGetData(gate, MetalDetectorVisuals.State, out MetalDetectorVisualState state), Is.True);
            return state;
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SecretModeRescansEveryone(bool withContraband)
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() =>
        {
            var gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            var first = entities.SpawnEntity("MobHuman", map.GridCoords);
            var second = entities.SpawnEntity("MobHuman", map.GridCoords);
            var emag = new GotEmaggedEvent(first, EmagType.Interaction);
            entities.EventBus.RaiseLocalEvent(gate, ref emag);
            Assert.That(emag.Handled, Is.True);

            EntityUid? smuggler = null;
            if (withContraband)
            {
                var visitor = entities.SpawnEntity("MobHuman", map.GridCoords);
                var containers = entities.System<SharedContainerSystem>();
                var bag = containers.EnsureContainer<Container>(visitor, "bag");
                Assert.That(containers.Insert(entities.SpawnEntity("OrigamiBook", map.GridCoords), bag), Is.True);
                smuggler = visitor;
                detector.Visitors.Add(visitor);
            }

            detector.Visitors.Add(first);
            detector.Visitors.Add(second);
            entities.GetComponent<ApcPowerReceiverComponent>(gate).Powered = true;
            var restored = new PowerChangedEvent(true, 0f);
            entities.EventBus.RaiseLocalEvent(gate, ref restored);
            Assert.That(entities.HasComponent<ElectrocutedComponent>(first), Is.True);
            Assert.That(entities.HasComponent<ElectrocutedComponent>(second), Is.True);
            if (smuggler is { } exempt)
                Assert.That(entities.HasComponent<ElectrocutedComponent>(exempt), Is.False);
        });
    }
}
