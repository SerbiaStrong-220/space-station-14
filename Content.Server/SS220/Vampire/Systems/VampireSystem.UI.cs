// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.Actions.Components;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.UI;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    private void InitializeUi()
    {
        SubscribeLocalEvent<VampireComponent, VampireBookRequest>(OnBookRequest);
        SubscribeLocalEvent<VampireComponent, BoundUIOpenedEvent>(OnBookOpened);
        SubscribeLocalEvent<VampireComponent, BoundUIClosedEvent>(OnBookClosed);
        SubscribeLocalEvent<VampireComponent, BoundUserInterfaceMessageAttempt>(OnBookInput);
    }

    private void OnBookOpened(Entity<VampireComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is VampireBookKey.Book && args.Actor == ent.Owner &&
            ent.Comp.Actions.TryGetValue(VampireAbility.Book, out var action))
        {
            _actions.SetToggled(action, true);
        }
    }

    private void OnBookClosed(Entity<VampireComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is VampireBookKey.Book && args.Actor == ent.Owner &&
            ent.Comp.Actions.TryGetValue(VampireAbility.Book, out var action))
        {
            _actions.SetToggled(action, false);
        }
    }

    private static void OnBookInput(Entity<VampireComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is VampireBookKey.Book && args.Actor != ent.Owner)
        {
            args.Cancel();
        }
    }

    private void OnBookRequest(Entity<VampireComponent> ent, ref VampireBookRequest args)
    {
        if (args.Actor == ent.Owner && _mobs.IsAlive(ent))
        {
            RefreshBook(ent);
        }
    }

    private int CooldownSeconds(Entity<VampireComponent> ent, VampireAbility ability)
    {
        if (!ent.Comp.Actions.TryGetValue(ability, out var action) ||
            !TryComp<ActionComponent>(action, out var comp))
            return 0;

        var now = _timing.CurTime;
        var remaining = (comp.Cooldown?.End ?? now) - now;

        return Math.Max(0, (int) Math.Ceiling(remaining.TotalSeconds));
    }

    private void RefreshBook(Entity<VampireComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, VampireBookKey.Book, ent.Owner))
            return;

        var vampire = ent.Comp;
        var feedCooldown = CooldownSeconds(ent, VampireAbility.Feed);
        var hypnosisCooldown = CooldownSeconds(ent, VampireAbility.Hypnosis);
        var canFeed = feedCooldown == 0 && _mobs.IsAlive(ent) && CanBeginFeed(ent);
        var canHypnotize = hypnosisCooldown == 0 &&
            vampire.Blood >= HypnosisCost && _mobs.IsAlive(ent);

        var view = new VampireBookState(
            (int) vampire.Blood,
            (int) Capacity,
            vampire.InHunger,
            vampire.Prey != null,
            feedCooldown,
            canFeed,
            hypnosisCooldown,
            canHypnotize);

        // A replicated BUI state would expose this ledger to all observers of the entity.
        _ui.ServerSendUiMessage(ent.Owner, VampireBookKey.Book, new VampireBookDataMessage(view), ent.Owner);
    }
}
