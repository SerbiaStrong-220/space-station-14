// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;

namespace Content.Shared.Nutrition;

public sealed partial class EatingDoAfterEvent
{
    public NetEntity? PlatedFood;

    public override DoAfterEvent Clone() => new EatingDoAfterEvent { PlatedFood = PlatedFood };
}
