// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.SS220.StaminaDamageConversion;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.SS220.Tests;

public sealed class StaminaDamageConversionTest : GameTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    [TestCase(true, 2.5f)]
    [TestCase(false, 12f)]
    public async Task BluntConversionPreservesMeleeResistance(bool melee, float expected)
    {
        var pair = Pair;
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.ResolveDependency<IEntityManager>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var systems = server.ResolveDependency<IEntitySystemManager>();
            var damage = systems.GetEntitySystem<DamageableSystem>();
            var staminaSystem = systems.GetEntitySystem<SharedStaminaSystem>();

            var target = entities.SpawnEntity("MobHuman", map.MapCoords);
            var resistance = entities.EnsureComponent<StaminaResistanceComponent>(target);
            resistance.DamageCoefficient = 0.5f;
            entities.EnsureComponent<StaminaDamageConversionComponent>(target);
            var stamina = entities.GetComponent<StaminaComponent>(target);
            var initial = stamina.StaminaDamage;
            var blunt = prototypes.Index(Blunt);

            damage.ChangeDamage(target, new DamageSpecifier(blunt, 10),
                ignoreResistances: true,
                ignoreGlobalModifiers: true,
                meleeBluntStaminaDamageFactor: melee ? FixedPoint2.New(0.5f) : null);

            Assert.That(stamina.StaminaDamage - initial,
                Is.EqualTo(expected * staminaSystem.UniversalStaminaDamageModifier).Within(0.001f));
        });
    }
}
