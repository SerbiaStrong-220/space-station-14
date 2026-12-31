// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.IntegrationTests.Fixtures;
using Content.Shared.Sprite;
using Content.Shared.SS220.RandomSpriteFixture;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.SS220.Tests;

public sealed class RandomSpriteFixtureTest : GameTest
{
    [Test]
    public async Task SpawnedBoxFixtureMatchesSelectedSprite()
    {
        var pair = Pair;
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.ResolveDependency<IEntityManager>();
            var systems = server.ResolveDependency<IEntitySystemManager>();
            var fixtures = systems.GetEntitySystem<FixtureSystem>();

            for (var i = 0; i < 20; i++)
            {
                var box = entities.SpawnEntity("BoxRandom", map.MapCoords);
                var comp = entities.GetComponent<RandomSpriteFixtureComponent>(box);
                var sprite = entities.GetComponent<RandomSpriteComponent>(box);
                Box2? bounds = null;
                foreach (var (state, _) in sprite.Selected.Values)
                {
                    if (comp.Bounds.TryGetValue(state, out var stateBounds))
                        bounds = bounds?.Union(stateBounds) ?? stateBounds;
                }

                Assert.That(bounds, Is.Not.Null);
                var expected = new PolygonShape();
                expected.SetAsBox(bounds!.Value);
                var fixture = fixtures.GetFixtureOrNull(box, comp.FixtureId);
                Assert.That(fixture, Is.Not.Null);
                Assert.That(fixture!.Shape, Is.EqualTo(expected));
            }
        });
    }
}
