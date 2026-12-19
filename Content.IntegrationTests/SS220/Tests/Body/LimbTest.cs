// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Body;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SS220.Body;
using Content.Shared.SS220.Pathology;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.SS220.Tests.Body;

[TestFixture]
public sealed class LimbTest
{
    private static readonly ProtoId<OrganCategoryPrototype> ArmLeftCategory = "ArmLeft";
    private static readonly ProtoId<OrganCategoryPrototype> HandLeftCategory = "HandLeft";
    private static readonly ProtoId<PathologyPrototype> ArmDislocationProto = "LeftArmDislocation";
    private static readonly ProtoId<PathologyPrototype> HandDislocationProto = "LeftHandDislocation";
    private static readonly ProtoId<PathologyPrototype> MissingArmProto = "MissingArmLeft";
    private static readonly ProtoId<PathologyPrototype> MissingHandProto = "MissingHandLeft";

    [Test]
    public async Task SeveredArmTakesHandTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false
        });

        var mapData = await pair.CreateTestMap();
        var server = pair.Server;
        var entMng = server.ResolveDependency<IEntityManager>();
        var pathologySystem = entMng.System<SharedPathologySystem>();
        var bodySystem = entMng.System<BodySystem>();
        var handsSystem = entMng.System<SharedHandsSystem>();
        var containerSystem = entMng.System<SharedContainerSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entMng.SpawnEntity("MobHuman", mapData.MapCoords);

            Assert.That(pathologySystem.TryAddPathology(human, ArmDislocationProto), Is.True);
            Assert.That(pathologySystem.TryAddPathology(human, HandDislocationProto), Is.True);
            Assert.That(handsSystem.GetHandCount(human), Is.EqualTo(2));

            Assert.That(bodySystem.TryExtractOrgan(human, ArmLeftCategory, out var arm), Is.True);
            Assert.That(containerSystem.TryGetContainer(arm!.Value, LimbComponent.ContainerId, out var attached), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(bodySystem.HasOrganCategory(human, HandLeftCategory), Is.False, "The hand must leave the body with its arm");
                Assert.That(attached!.ContainedEntities, Has.Count.EqualTo(1));
                Assert.That(bodySystem.IsOrganOfCategory(attached.ContainedEntities[0], HandLeftCategory), Is.True);
                Assert.That(handsSystem.GetHandCount(human), Is.EqualTo(1));
                Assert.That(pathologySystem.HavePathology(human, MissingArmProto), Is.True);
                Assert.That(pathologySystem.HavePathology(human, MissingHandProto), Is.True);
                Assert.That(pathologySystem.HavePathology(human, ArmDislocationProto), Is.False);
                Assert.That(pathologySystem.HavePathology(human, HandDislocationProto), Is.False);
            });

            Assert.That(bodySystem.TryInsertOrgan(human, arm.Value.Owner), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(bodySystem.HasOrganCategory(human, HandLeftCategory), Is.True, "The attached arm must bring its hand back");
                Assert.That(attached.ContainedEntities, Is.Empty);
                Assert.That(handsSystem.GetHandCount(human), Is.EqualTo(2));
                Assert.That(pathologySystem.HavePathology(human, MissingArmProto), Is.False);
                Assert.That(pathologySystem.HavePathology(human, MissingHandProto), Is.False);
                Assert.That(pathologySystem.HavePathology(human, ArmDislocationProto), Is.True);
                Assert.That(pathologySystem.HavePathology(human, HandDislocationProto), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }
}
