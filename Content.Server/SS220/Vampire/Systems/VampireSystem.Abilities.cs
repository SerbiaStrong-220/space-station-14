// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.Actions.Components;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.Events;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    private void InitializeAbilities()
    {
        SubscribeLocalEvent<VampireComponent, VampireUseActionEvent>(OnUse);
    }

    private void OnUse(Entity<VampireComponent> ent, ref VampireUseActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner)
            return;

        if (!_mobs.IsAlive(ent))
            return;

        if (!ent.Comp.Actions.TryGetValue(args.Ability, out var granted) || granted != args.Action.Owner)
            return;

        if (!TryComp<ActionComponent>(granted, out var action))
            return;

        if (!action.Enabled || action.Cooldown?.End > _timing.CurTime)
            return;

        if (args.Ability != VampireAbility.Feed || !TryBeginFeed(ent))
            return;

        args.Handled = true;
        RefreshBlood(ent);
    }
}
