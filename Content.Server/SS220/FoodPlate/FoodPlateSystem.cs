// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Destructible;
using Content.Shared.SS220.FoodPlate;
using Content.Shared.Throwing;
using Robust.Shared.Containers;

namespace Content.Server.SS220.FoodPlate;

public sealed partial class FoodPlateSystem : EntitySystem
{
    private const float SpillRadius = 0.25f;

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FoodPlateComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<FoodPlateComponent, DestructionEventArgs>(OnDestroyed);
    }

    private void OnLand(Entity<FoodPlateComponent> ent, ref LandEvent args)
    {
        Spill(ent);
    }

    private void OnDestroyed(Entity<FoodPlateComponent> ent, ref DestructionEventArgs args)
    {
        Spill(ent);
    }

    private void Spill(Entity<FoodPlateComponent> ent)
    {
        if (ent.Comp.Contents.ContainedEntities.Count == 0)
            return;

        var center = _transform.GetMoverCoordinates(ent);
        var foods = _containers.EmptyContainer(ent.Comp.Contents, true, center);
        if (foods.Count <= 1)
            return;

        for (var i = 0; i < foods.Count; i++)
        {
            var angle = MathF.Tau * i / foods.Count;
            var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * SpillRadius;
            _transform.SetCoordinates(foods[i], center.Offset(offset));
        }
    }
}
