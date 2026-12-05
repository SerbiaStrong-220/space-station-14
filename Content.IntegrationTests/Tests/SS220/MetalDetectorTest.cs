// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.SS220.MetalDetector;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.SS220.MetalDetector;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.SS220.MetalDetector;

[TestFixture]
[TestOf(typeof(MetalDetectorSystem))]
public sealed class MetalDetectorTest : GameTest
{
    /// <summary>
    /// The security button respects access; the sprite follows the switch and the power supply.
    /// </summary>
    [Test]
    public async Task SwitchAndPowerVisualsTest()
    {
        var pair = Pair;
        var server = pair.Server;

        await server.WaitIdleAsync();

        var entMan = server.ResolveDependency<IEntityManager>();
        var appearance = entMan.System<SharedAppearanceSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var gate = entMan.SpawnEntity("MetalDetector", map.GridCoords);

            var comp = entMan.GetComponent<MetalDetectorComponent>(gate);
            var reader = entMan.GetComponent<AccessReaderComponent>(gate);
            var access = entMan.System<AccessReaderSystem>();
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(gate);

            // Without an ID card the button does nothing.
            entMan.EventBus.RaiseLocalEvent(gate, new ActivateInWorldEvent(user, gate, true));
            Assert.That(comp.SwitchedOn, Is.True, "a visitor without access must not switch the gate off");

            // Removing the access list emulates an authorized security officer.
            access.TryClearAccesses((gate, reader));

            entMan.EventBus.RaiseLocalEvent(gate, new ActivateInWorldEvent(user, gate, true));
            Assert.That(comp.SwitchedOn, Is.False, "the button must switch the gate off");
            Assert.That(GetState(appearance, gate), Is.EqualTo(MetalDetectorVisualState.Off));

            // Power is back and the gate is switched on: the usual sprite is shown.
            comp.SwitchedOn = true;
            receiver.Powered = true;
            var powerBack = new PowerChangedEvent(true, 0f);
            entMan.EventBus.RaiseLocalEvent(gate, ref powerBack);
            Assert.That(GetState(appearance, gate), Is.EqualTo(MetalDetectorVisualState.Normal));

            // Lost power: amber emergency lights for a few seconds.
            receiver.Powered = false;
            var powerLost = new PowerChangedEvent(false, 0f);
            entMan.EventBus.RaiseLocalEvent(gate, ref powerLost);
            Assert.That(GetState(appearance, gate), Is.EqualTo(MetalDetectorVisualState.NoPower));
        });

        await server.WaitIdleAsync();
    }

    private static MetalDetectorVisualState GetState(SharedAppearanceSystem appearance, EntityUid gate)
    {
        Assert.That(appearance.TryGetData(gate, MetalDetectorVisuals.State, out MetalDetectorVisualState state),
            Is.True, "the gate must set its visual state");
        return state;
    }
}
