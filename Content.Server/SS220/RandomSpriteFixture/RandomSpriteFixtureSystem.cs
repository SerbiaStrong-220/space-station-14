// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Sprite;
using Content.Shared.Sprite;
using Content.Shared.SS220.RandomSpriteFixture;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.SS220.RandomSpriteFixture;

public sealed partial class RandomSpriteFixtureSystem : EntitySystem
{
    [Dependency] private FixtureSystem _fixture = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomSpriteFixtureComponent, MapInitEvent>(OnMapInit, after: [typeof(RandomSpriteSystem)]);
    }

    private void OnMapInit(Entity<RandomSpriteFixtureComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<RandomSpriteComponent>(ent, out var randomSprite))
            return;

        Box2? bounds = null;
        foreach (var (state, _) in randomSprite.Selected.Values)
        {
            if (ent.Comp.Bounds.TryGetValue(state, out var stateBounds))
                bounds = bounds?.Union(stateBounds) ?? stateBounds;
        }

        if (bounds != null)
            SetBounds(ent, bounds.Value);
    }

    private void SetBounds(Entity<RandomSpriteFixtureComponent> ent, Box2 bounds)
    {
        var id = ent.Comp.FixtureId;
        if (!TryComp<PhysicsComponent>(ent, out var body) ||
            !TryComp<FixturesComponent>(ent, out var manager))
            return;

        if (bounds.Width <= 0f || bounds.Height <= 0f ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height))
        {
            Log.Error($"Invalid random sprite bounds for {ent.Owner}: {bounds}");
            return;
        }

        var old = _fixture.GetFixtureOrNull(ent, id, manager);
        if (old == null)
            return;

        var shape = new PolygonShape();
        shape.SetAsBox(bounds);

        _fixture.DestroyFixture(ent, id, old, false, body, manager);
        if (_fixture.TryCreateFixture(
            ent,
            shape,
            id,
            old.Density,
            old.Hard,
            old.CollisionLayer,
            old.CollisionMask,
            old.Friction,
            old.Restitution,
            manager: manager,
            body: body))
            return;

        Log.Error($"Failed to resize fixture {id} on {ent.Owner}; restoring original fixture.");
        if (!_fixture.TryCreateFixture(
            ent,
            old.Shape,
            id,
            old.Density,
            old.Hard,
            old.CollisionLayer,
            old.CollisionMask,
            old.Friction,
            old.Restitution,
            manager: manager,
            body: body))
        {
            Log.Error($"Failed to restore fixture {id} on {ent.Owner}.");
        }
    }
}
