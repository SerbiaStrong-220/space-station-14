// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power;
using Content.Server.Power.Components;
using Content.Server.SS220.MetalDetector;
using Content.Server.Wires;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Rotatable;
using Content.Shared.SS220.MetalDetector;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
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
            detector.DisabledUntil = timing.CurTime + interval;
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
            Assert.That(detector.DisabledUntil, Is.EqualTo(now + interval));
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

    [Test]
    public async Task SwitchAnchorAndPower()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() =>
        {
            var gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var user = entities.SpawnEntity("MobHuman", map.GridCoords);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            var receiver = entities.GetComponent<ApcPowerReceiverComponent>(gate);
            var transform = entities.System<SharedTransformSystem>();
            var appearance = entities.System<SharedAppearanceSystem>();
            var reader = entities.GetComponent<AccessReaderComponent>(gate);
            var wire = entities.System<WiresSystem>().TryGetWires<PowerWireAction>(gate).Single();
            Assert.That(wire.Action!.Cut(user, wire), Is.True);
            Assert.That(receiver.PowerDisabled, Is.True);
            Assert.That(wire.Action.Mend(user, wire), Is.True);
            Assert.That(receiver.PowerDisabled, Is.False);

            void Toggle() => entities.EventBus.RaiseLocalEvent(gate, new ActivateInWorldEvent(user, gate, true));

            Toggle();
            Assert.That(detector.SwitchedOn, Is.True);
            Assert.That(receiver.Load, Is.EqualTo(250f));
            entities.System<AccessReaderSystem>().TryClearAccesses((gate, reader));
            Toggle();
            Assert.That(receiver.Load, Is.Zero);
            detector.Visitors.Add(user);
            var second = entities.SpawnEntity("MobHuman", map.GridCoords);
            detector.Visitors.Add(second);
            detector.ThrownItems.Add(entities.SpawnEntity("EnergyKatana", map.GridCoords));
            receiver.Powered = true;
            var restored = new PowerChangedEvent(true, 0f);
            entities.EventBus.RaiseLocalEvent(gate, ref restored);
            Assert.That(detector.ReactionEndsAt, Is.EqualTo(TimeSpan.Zero));
            Toggle();
            Assert.That(receiver.Load, Is.EqualTo(250f));
            Assert.That(detector.ReactionEndsAt, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(detector.Visitors, Has.Count.EqualTo(2));
            var cooldown = detector.NextFeedback;
            entities.EventBus.RaiseLocalEvent(gate, ref restored);
            Assert.That(detector.NextFeedback, Is.EqualTo(cooldown));
            transform.Unanchor(gate);
            Assert.That(detector.Visitors, Is.Empty);
            Assert.That(detector.ThrownItems, Is.Empty);
            Assert.That(receiver.Load, Is.Zero);
            Assert.That(appearance.TryGetData(gate, MetalDetectorVisuals.State, out MetalDetectorVisualState state), Is.True);
            Assert.That(state, Is.EqualTo(MetalDetectorVisualState.Off));
            Assert.That(transform.AnchorEntity(gate), Is.True);
            Assert.That(receiver.Load, Is.EqualTo(250f));
        });
    }

    [Test]
    public async Task TemporaryBypass()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid gate = default;
        await server.WaitAssertion(() =>
        {
            gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var user = entities.SpawnEntity("MobHuman", map.GridCoords);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            Assert.That(detector.EmagDuration, Is.EqualTo(TimeSpan.FromMinutes(1)));
            detector.EmagDuration = TimeSpan.FromSeconds(0.25);
            var emag = new GotEmaggedEvent(user, EmagType.Interaction);
            entities.EventBus.RaiseLocalEvent(gate, ref emag);
            Assert.That(emag.Handled && emag.Repeatable, Is.True);
            var deadline = detector.DisabledUntil;
            var second = new GotEmaggedEvent(user, EmagType.Interaction);
            entities.EventBus.RaiseLocalEvent(gate, ref second);
            Assert.That(second.Handled, Is.False);
            detector.ThrownItems.Add(entities.SpawnEntity("WeaponShotgunHushpup", map.GridCoords));
            entities.GetComponent<ApcPowerReceiverComponent>(gate).Powered = true;
            var restored = new PowerChangedEvent(true, 0f);
            entities.EventBus.RaiseLocalEvent(gate, ref restored);
            Assert.That(detector.DisabledUntil, Is.EqualTo(deadline));
            Assert.That(detector.ReactionEndsAt, Is.EqualTo(TimeSpan.Zero));
        });

        await server.WaitRunTicks(timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            Assert.That(detector.DisabledUntil, Is.Null);
            entities.GetComponent<ApcPowerReceiverComponent>(gate).Powered = true;
            var restored = new PowerChangedEvent(true, 0f);
            entities.EventBus.RaiseLocalEvent(gate, ref restored);
            Assert.That(detector.ReactionEndsAt, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task ScanRealPrototypes()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        await server.WaitAssertion(() =>
        {
            var containers = entities.System<SharedContainerSystem>();
            var gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            entities.GetComponent<ApcPowerReceiverComponent>(gate).Powered = true;
            detector.FeedbackCooldown = TimeSpan.Zero;

            void Check(string visitor, string item, bool alarm, bool implanted = false)
            {
                var target = entities.SpawnEntity(visitor, map.GridCoords);
                var pocket = containers.EnsureContainer<Container>(target, "test-pocket");
                var bag = entities.SpawnEntity("BoxCardboard", map.GridCoords);
                Assert.That(containers.Insert(bag, pocket), Is.True);
                if (implanted)
                    entities.EnsureComponent<ImplantedComponent>(bag);

                var inside = containers.EnsureContainer<Container>(bag, implanted ? ImplanterComponent.ImplantSlotId : "test-bag");
                Assert.That(containers.Insert(entities.SpawnEntity(item, map.GridCoords), inside), Is.True);
                detector.Visitors.Clear();
                detector.Visitors.Add(target);
                detector.ReactionEndsAt = TimeSpan.Zero;
                var restored = new PowerChangedEvent(true, 0f);
                entities.EventBus.RaiseLocalEvent(gate, ref restored);
                Assert.That(detector.ReactionEndsAt != TimeSpan.Zero, Is.EqualTo(alarm), $"{visitor} carrying {item}");
            }

            Check("MobHuman", "MonkeyCubeBox", false);
            Check("MobHuman", "CameraBug", true);
            Check("MobHuman", "StimpackDQ", false);
            Check("MobHuman", "ClothingBackpackSpaceNinjaFake", false);
            Check("MobHuman", "WeaponPistolViperToy", false);
            Check("MobHuman", "ClothingHeadHelmetSpaceNinja", false);
            Check("MobHuman", "ClothingOuterHardsuitERTMedical", false);
            Check("MobHuman", "Implanter", false);
            Check("MobHuman", "StorageImplanter", true);
            Check("MobHuman", "EnergySword", true);
            Check("MobHuman", "WeaponShotgunHushpup", true);
            Check("MobHuman", "EnergyKatana", true);
            Check("MobHuman", "EnergySword", false, implanted: true);
            Check("MobHuman", "WeaponPistolMk58", true);
            Check("SecurityIDCard", "WeaponPistolMk58", false);
            Check("SecurityIDCard", "WeaponShotgunHushpup", true);
            Check("BartenderIDCard", "WeaponShotgunDoubleBarreled", false);
        });
    }

    [Test]
    public async Task SensorTracksVisitor()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        EntityUid gate = default;
        EntityUid visitor = default;
        await server.WaitAssertion(() =>
        {
            gate = entities.SpawnEntity("MetalDetector", map.GridCoords);
            var receiver = entities.GetComponent<ApcPowerReceiverComponent>(gate);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            var center = entities.GetComponent<TransformComponent>(gate).Coordinates;
            visitor = entities.SpawnEntity("MobHuman", center);
            var containers = entities.System<SharedContainerSystem>();
            var pocket = containers.EnsureContainer<Container>(visitor, "test-pocket");
            Assert.That(containers.Insert(entities.SpawnEntity("EnergyKatana", center), pocket), Is.True);
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            var detector = entities.GetComponent<MetalDetectorComponent>(gate);
            Assert.That(detector.Visitors, Does.Contain(visitor));
            Assert.That(detector.ReactionEndsAt, Is.GreaterThan(TimeSpan.Zero));
            entities.System<SharedTransformSystem>().SetCoordinates(visitor, new EntityCoordinates(map.Grid, 4, 4));
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<MetalDetectorComponent>(gate).Visitors, Is.Empty);
        });
    }

    [Test]
    public async Task ClientDisplaysPowerAndPanelStates()
    {
        var client = Pair.Client;
        var entities = client.ResolveDependency<IEntityManager>();
        await client.WaitAssertion(() =>
        {
            var gate = entities.Spawn("MetalDetector");
            var sprite = entities.GetComponent<SpriteComponent>(gate);
            var sprites = entities.System<SpriteSystem>();
            var appearance = entities.System<AppearanceSystem>();

            void CheckLayer(string key, bool visible, string state)
            {
                Assert.That(sprites.LayerMapTryGet((gate, sprite), key, out var index, false), Is.True);
                Assert.That(sprites.TryGetLayer((gate, sprite), index, out var layer, false), Is.True);
                Assert.That(layer.Visible, Is.EqualTo(visible), key);
                if (visible)
                {
                    Assert.That(sprites.LayerGetRsiState((gate, sprite), index).ToString(), Is.EqualTo(state));
                    Assert.That(layer.ActualRsi.TryGetState(state, out _), Is.True);
                }
            }

            foreach (var open in new[] { false, true })
            {
                appearance.SetData(gate, WiresVisuals.MaintenancePanelState, open);
                foreach (var state in Enum.GetValues<MetalDetectorVisualState>())
                {
                    appearance.SetData(gate, MetalDetectorVisuals.State, state);
                    appearance.OnChangeData(gate, sprite);
                    var frame = state is MetalDetectorVisualState.NoPower or MetalDetectorVisualState.Off
                        ? "scangate_black" : "scangate";
                    CheckLayer("icon_closed", !open, frame);
                    CheckLayer("icon_open", open, frame + "_open");
                    CheckLayer("beam", state != MetalDetectorVisualState.Off, state switch
                    {
                        MetalDetectorVisualState.Alarm => "alarm",
                        MetalDetectorVisualState.NoPower => "emergency",
                        _ => "passive",
                    });
                }
            }
        });
    }
}
