// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.EntityEffects;
using Content.Shared.SS220.Vampire.EntityEffects;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireHolyWaterSystem : EntityEffectSystem<VampireComponent, VampireHolyWaterReaction>
{
    [Dependency] private VampireSystem _vampire = default!;

    protected override void Effect(Entity<VampireComponent> ent, ref EntityEffectEvent<VampireHolyWaterReaction> args)
    {
        _vampire.MetabolizeHolyWater(ent, args.Effect.Units * args.Scale);
    }
}
