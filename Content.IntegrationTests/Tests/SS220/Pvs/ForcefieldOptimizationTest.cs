// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#nullable enable
using System.Numerics;
using System.Collections.Generic;
using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Server.SS220.Forcefield.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Physics;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.IntegrationTests.Fixtures;
using Content.Shared.SS220.Forcefield.Components;
using Content.Shared.SS220.Forcefield.Shapes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.SS220.Pvs;

[TestFixture]
public sealed class ForcefieldOptimizationTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task TranslationKeepsFixturesAndRotationRebuilds()
    {
        var map = await Pair.CreateTestMap();
        var physics = Server.System<SharedPhysicsSystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid field = default;
        object? rotatedFixture = null;

        await Server.WaitAssertion(() =>
        {
            field = SEntMan.SpawnEntity("forcefield220", new EntityCoordinates(map.MapUid, 10f, 10f));
            var comp = SEntMan.GetComponent<ForcefieldComponent>(field);
            var shape = (ForcefieldParabola) comp.Params.Shape;
            var fixtures = SEntMan.GetComponent<FixturesComponent>(field);
            var initial = fixtures.Fixtures["shape0"];
            var initialRotation = shape.OwnerRotation;
            var before = physics.GetWorldAABB(field);
            Assert.That(RayHitsField(before), Is.True, "The original broadphase fixture must be raycastable.");

            // Move farther than the old bounds, so stale broadphase proxies would be detected.
            var delta = new Vector2(20f, 0f);
            transform.SetCoordinates(field, new EntityCoordinates(map.MapUid, transform.GetMapCoordinates(field).Position + delta));
            var after = physics.GetWorldAABB(field);
            Assert.That(fixtures.Fixtures["shape0"], Is.SameAs(initial));
            Assert.That(shape.OwnerRotation, Is.EqualTo(initialRotation));
            Assert.That(after.Center.X - before.Center.X, Is.EqualTo(delta.X).Within(0.001f));
            Assert.That(after.Center.Y - before.Center.Y, Is.EqualTo(delta.Y).Within(0.001f));
            Assert.That(RayHitsField(before), Is.False, "A pure translation must remove the old physics proxies.");
            Assert.That(RayHitsField(after), Is.True, "The same fixtures must be raycastable at the new location.");

            transform.SetLocalRotation(field, Angle.FromDegrees(90));
            Assert.That(shape.OwnerRotation, Is.EqualTo(SEntMan.GetComponent<TransformComponent>(field).LocalRotation));
            rotatedFixture = fixtures.Fixtures["shape0"];
            Assert.That(rotatedFixture, Is.Not.SameAs(initial));

            shape.Width += 1f;
            Assert.That(shape.Dirty, Is.True);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var fixtures = SEntMan.GetComponent<FixturesComponent>(field);
            Assert.That(fixtures.Fixtures["shape0"], Is.Not.SameAs(rotatedFixture));
            Assert.That(SEntMan.GetComponent<ForcefieldComponent>(field).Params.Shape.Dirty, Is.False);
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(map.MapUid));

        bool RayHitsField(Box2 bounds)
        {
            var origin = new Vector2(bounds.Center.X, bounds.Top + 1f);
            var ray = new CollisionRay(origin, -Vector2.UnitY, (int) CollisionGroup.BulletImpassable);
            return physics.IntersectRay(map.MapId, ray, bounds.Height + 2f, returnOnFirstHit: false)
                .Any(hit => hit.HitEntity == field);
        }
    }

    [Test]
    public async Task GeneratorsPreserveShapesChargeAndCollision()
    {
        var map = await Pair.CreateTestMap();
        var generators = Server.System<ForcefieldGeneratorSystem>();
        var fields = Server.System<ForcefieldSystem>();
        var batteries = Server.System<BatterySystem>();
        var damage = Server.System<DamageableSystem>();
        var physics = Server.System<SharedPhysicsSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var removedFields = new List<EntityUid>();

        await Server.WaitAssertion(() =>
        {
            var grid = map.GridCoords.EntityId;
            var gridPosition = transform.GetMapCoordinates(grid).Position;
            var variants = new[]
            {
                ("ForcefieldGeneratorParabola", typeof(ForcefieldParabola)),
                ("ForcefieldGeneratorCircle", typeof(ForcefieldCircle)),
                ("ForcefieldGeneratorEllipse", typeof(ForcefieldEllipse)),
            };
            foreach (var (prototype, shapeType) in variants)
            {
                var generator = SEntMan.SpawnEntity(prototype, new EntityCoordinates(grid, 0.5f, 0.5f));
                var gen = SEntMan.GetComponent<ForcefieldGeneratorComponent>(generator);
                var battery = SEntMan.GetComponent<BatteryComponent>(generator);
                batteries.SetCharge((generator, battery), battery.MaxCharge);
                generators.SetActive((generator, gen), true);
                Assert.That(gen.Active && gen.FieldEnabled, Is.True);
                Assert.That(gen.FieldEntity, Is.Not.Null);
                var field = SEntMan.GetEntity(gen.FieldEntity)!.Value;
                var fieldComp = SEntMan.GetComponent<ForcefieldComponent>(field);
                var fixture = SEntMan.GetComponent<FixturesComponent>(field).Fixtures["shape0"];
                Assert.That(fieldComp.Params.Shape, Is.TypeOf(shapeType));
                Assert.That(fieldComp.FieldOwner, Is.EqualTo(SEntMan.GetNetEntity(generator)));
                Assert.That(SEntMan.GetComponent<TransformComponent>(field).ParentUid, Is.EqualTo(generator));
                Assert.That(fixture.CollisionLayer, Is.EqualTo((int) CollisionGroup.BulletImpassable));

                var previousCharge = batteries.GetCharge((generator, battery));
                Assert.That(damage.TryChangeDamage(field, new DamageSpecifier { DamageDict = new() { ["Forcefield"] = 5 } }, out var applied,
                    ignoreResistances: true, ignoreGlobalModifiers: true), Is.True);
                Assert.That(applied.GetTotal().Float(), Is.EqualTo(5f));
                Assert.That(previousCharge - batteries.GetCharge((generator, battery)), Is.EqualTo(5f * gen.DamageToEnergyCoefficient).Within(0.01f));

                // A moving parent grid must carry the field and its existing fixtures with it.
                var before = physics.GetWorldAABB(field);
                transform.SetCoordinates(grid, new EntityCoordinates(map.MapUid, gridPosition + new Vector2(20f, 0f)));
                var after = physics.GetWorldAABB(field);
                Assert.That(SEntMan.GetComponent<FixturesComponent>(field).Fixtures["shape0"], Is.SameAs(fixture));
                Assert.That(after.Center.X - before.Center.X, Is.EqualTo(20f).Within(0.001f));

                // Test the directed collision/hitscan rules against explicit inside/outside points.
                var inside = FindPoint(true);
                var outside = FindPoint(false);
                Assert.That(fields.ShouldCollide((field, fieldComp), inside), Is.False);
                Assert.That(fields.ShouldCollide((field, fieldComp), outside), Is.True);
                var insideHit = new AttemptHitscanRaycastHitEvent(inside);
                var outsideHit = new AttemptHitscanRaycastHitEvent(outside);
                SEntMan.EventBus.RaiseLocalEvent(field, ref insideHit);
                SEntMan.EventBus.RaiseLocalEvent(field, ref outsideHit);
                Assert.That(insideHit.Cancelled, Is.True);
                Assert.That(outsideHit.Cancelled, Is.False);

                var insidePhysics = SEntMan.GetComponent<PhysicsComponent>(inside);
                var insideFixture = SEntMan.GetComponent<FixturesComponent>(inside).Fixtures.Values.First();
                var outsidePhysics = SEntMan.GetComponent<PhysicsComponent>(outside);
                var outsideFixture = SEntMan.GetComponent<FixturesComponent>(outside).Fixtures.Values.First();
                var fieldPhysics = SEntMan.GetComponent<PhysicsComponent>(field);
                var movingOut = new PreventCollideEvent(field, inside, fieldPhysics, insidePhysics, fixture, insideFixture);
                var movingIn = new PreventCollideEvent(field, outside, fieldPhysics, outsidePhysics, fixture, outsideFixture);
                SEntMan.EventBus.RaiseLocalEvent(field, ref movingOut);
                SEntMan.EventBus.RaiseLocalEvent(field, ref movingIn);
                Assert.That(movingOut.Cancelled, Is.True);
                Assert.That(movingIn.Cancelled, Is.False);
                Assert.That(SEntMan.GetComponent<PassForcefieldsComponent>(inside).PassedForcefields, Does.Contain(SEntMan.GetNetEntity(field)));
                SEntMan.DeleteEntity(inside);
                SEntMan.DeleteEntity(outside);

                // Deactivation removes the owned field and retains no live field reference.
                generators.SetActive((generator, gen), false);
                Assert.That(gen.Active || gen.FieldEnabled, Is.False);
                Assert.That(gen.FieldEntity, Is.Null);
                Assert.That(SEntMan.IsQueuedForDeletion(field), Is.True);
                removedFields.Add(field);
                SEntMan.DeleteEntity(generator);
                transform.SetCoordinates(grid, new EntityCoordinates(map.MapUid, gridPosition));

                EntityUid FindPoint(bool isInside)
                {
                    var shape = fieldComp.Params.Shape;
                    for (var x = -10; x <= 10; x++)
                    {
                        for (var y = -10; y <= 10; y++)
                        {
                            var local = new Vector2(x, y);
                            if (shape.IsInside(local) != isInside)
                                continue;

                            // A real virtual projectile supplies the Physics and Fixture components
                            // that the PreventCollideEvent normally receives from the engine.
                            return SEntMan.SpawnEntity("BulletGrenadeBaton", new EntityCoordinates(field, local));
                        }
                    }
                    throw new InvalidOperationException("No test point for forcefield shape.");
                }
            }
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(removedFields.All(uid => !SEntMan.EntityExists(uid)), Is.True));
        await Server.WaitPost(() => SEntMan.DeleteEntity(map.MapUid));
    }

    [Test]
    public async Task PassMembershipOnlyDirtyOnChange()
    {
        var map = await Pair.CreateTestMap();
        var physics = Server.System<SharedPhysicsSystem>();
        EntityUid probe = default;
        EntityUid first = default;
        EntityUid second = default;
        NetEntity remaining = default;
        GameTick initialTick = default;

        await Server.WaitAssertion(() =>
        {
            var position = new EntityCoordinates(map.MapUid, 10f, 10f);
            first = SEntMan.SpawnEntity("forcefield220", position);
            second = SEntMan.SpawnEntity("forcefield220", position);
            probe = SEntMan.SpawnEntity("Wrench", new EntityCoordinates(map.MapUid, physics.GetWorldAABB(first).Center));
            physics.SetCanCollide(probe, false);
            var pass = SEntMan.AddComponent<PassForcefieldsComponent>(probe);
            remaining = SEntMan.GetNetEntity(second);
            pass.PassedForcefields.Add(SEntMan.GetNetEntity(first));
            pass.PassedForcefields.Add(remaining);
            SEntMan.Dirty(probe, pass);
            initialTick = pass.LastModifiedTick;
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var pass = SEntMan.GetComponent<PassForcefieldsComponent>(probe);
            Assert.That(pass.PassedForcefields, Has.Count.EqualTo(2));
            Assert.That(pass.LastModifiedTick, Is.EqualTo(initialTick), "Unchanged pass lists must not be dirtied each tick.");
            SEntMan.DeleteEntity(first);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var pass = SEntMan.GetComponent<PassForcefieldsComponent>(probe);
            Assert.That(pass.PassedForcefields, Is.EqualTo(new[] { remaining }));
            Assert.That(pass.LastModifiedTick, Is.Not.EqualTo(initialTick));
            SEntMan.DeleteEntity(second);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<PassForcefieldsComponent>(probe), Is.False));
        await Server.WaitPost(() => SEntMan.DeleteEntity(map.MapUid));
    }
}
