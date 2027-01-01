// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.FoodPlate;

namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class IngestionSystem
{
    // Use the plate for reach and hand checks, but always consume the original food.
    private bool TryGetFoodPlate(EntityUid food, out EntityUid plate)
    {
        plate = Transform(food).ParentUid;
        return TryComp<FoodPlateComponent>(plate, out var comp) && comp.Contents.Contains(food);
    }

    private EatingDoAfterEvent CreateEatingDoAfterEvent(ref EntityUid food)
    {
        var eating = new EatingDoAfterEvent();
        if (TryGetFoodPlate(food, out var plate))
        {
            eating.PlatedFood = GetNetEntity(food);
            food = plate;
        }

        return eating;
    }

    private bool TryResolvePlateFood(ref EntityUid food, NetEntity? platedFood)
    {
        if (platedFood is not { } original)
            return true;

        var plate = food;
        food = GetEntity(original);
        return TryComp<FoodPlateComponent>(plate, out var comp)
            && comp.Contents.ContainedEntities.Count > 0
            && comp.Contents.ContainedEntities[^1] == food;
    }
}
