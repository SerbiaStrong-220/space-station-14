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
        if (args.UiKey is not VampireBookKey.Book || args.Actor != ent.Owner)
            return;

        ent.Comp.LastBookState = null;
        if (ent.Comp.Actions.TryGetValue(VampireAbility.Book, out var action))
            _actions.SetToggled(action, true);
    }

    private void OnBookClosed(Entity<VampireComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is not VampireBookKey.Book || args.Actor != ent.Owner)
            return;

        ent.Comp.LastBookState = null;
        if (ent.Comp.Actions.TryGetValue(VampireAbility.Book, out var action))
            _actions.SetToggled(action, false);
    }

    private bool TryToggleBook(Entity<VampireComponent> ent)
    {
        var wasOpen = _ui.IsUiOpen(ent.Owner, VampireBookKey.Book, ent.Owner);
        ent.Comp.OpeningBook = true;
        try
        {
            return _ui.TryToggleUi(ent.Owner, VampireBookKey.Book, ent.Owner) &&
                   _ui.IsUiOpen(ent.Owner, VampireBookKey.Book, ent.Owner) != wasOpen;
        }
        finally
        {
            ent.Comp.OpeningBook = false;
        }
    }

    private static void OnBookInput(Entity<VampireComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not VampireBookKey.Book)
            return;

        if (args.Actor != ent.Owner || (args.Message is OpenBoundInterfaceMessage && !ent.Comp.OpeningBook))
            args.Cancel();
    }

    private void OnBookRequest(Entity<VampireComponent> ent, ref VampireBookRequest args)
    {
        if (args.Actor != ent.Owner || !_mobs.IsAlive(ent))
            return;

        if (ent.Comp.LastBookState != null)
            return;

        RefreshBook(ent, initialRequest: true);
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

    private void RefreshBook(Entity<VampireComponent> ent, bool initialRequest = false)
    {
        if (!_ui.IsUiOpen(ent.Owner, VampireBookKey.Book, ent.Owner))
            return;

        var vampire = ent.Comp;
        // The owner sends a request after creating the client window. Do not mark the
        // initial snapshot as delivered before the window is ready to receive it.
        if (!initialRequest && vampire.LastBookState == null)
            return;

        var feedCooldown = CooldownSeconds(ent, VampireAbility.Feed);
        var hypnosisCooldown = CooldownSeconds(ent, VampireAbility.Hypnosis);
        var alive = _mobs.IsAlive(ent);
        var canFeed = alive && feedCooldown == 0 && CanBeginFeed(ent);
        var canHypnotize = alive && hypnosisCooldown == 0 && vampire.Blood >= HypnosisCost;

        var view = new VampireBookState(
            vampire.Experience,
            NeophyteExperienceRequired,
            vampire.Knowledge,
            vampire.Prey != null,
            feedCooldown,
            canFeed,
            hypnosisCooldown,
            canHypnotize);

        if (vampire.LastBookState == view)
            return;

        vampire.LastBookState = view;
        // A replicated BUI state would expose this ledger to all observers of the entity.
        _ui.ServerSendUiMessage(ent.Owner, VampireBookKey.Book, new VampireBookDataMessage(view), ent.Owner);
    }
}
