// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.UserInterface;

namespace Content.Shared.SS220.SetSelector;

public abstract partial class SharedSetSelectorSystem : EntitySystem
{
    [Dependency] private ActivatableUISystem _activatableUi = default!;
    [Dependency] protected SharedUserInterfaceSystem UI = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SetSelectorComponent, BoundUserInterfaceMessageAttempt>(OnUiMessageAttempt);
        SubscribeLocalEvent<SetSelectorComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<SetSelectorComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnUiMessageAttempt(Entity<SetSelectorComponent> selector, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled || !Equals(args.UiKey, SetSelectorUIKey.Key))
            return;

        if (TerminatingOrDeleted(selector) || EntityManager.IsQueuedForDeletion(selector)
            || (args.Message is OpenBoundInterfaceMessage && UI.IsUiOpen(selector.Owner, SetSelectorUIKey.Key)))
        {
            args.Cancel();
            return;
        }

        // Normal activation has already checked access before setting the current user.
        if (args.Message is not OpenBoundInterfaceMessage
            || (TryComp<ActivatableUIComponent>(selector, out var activatable) && activatable.CurrentSingleUser == args.Actor))
        {
            return;
        }

        if (!HasAccess(selector.Owner, args.Actor))
            args.Cancel();
    }

    protected bool HasAccess(EntityUid selector, EntityUid actor)
    {
        var access = new ActivatableUIOpenAttemptEvent(actor, silent: true);
        RaiseLocalEvent(selector, access);
        return !access.Cancelled;
    }

    private void OnUiOpened(Entity<SetSelectorComponent> selector, ref BoundUIOpenedEvent args)
    {
        // A direct BUI open can skip ActivatableUISystem's interaction handlers.
        if (Equals(args.UiKey, SetSelectorUIKey.Key)
            && TryComp<ActivatableUIComponent>(selector, out var activatable)
            && activatable.CurrentSingleUser != args.Actor)
        {
            _activatableUi.SetCurrentSingleUser(selector, args.Actor, activatable);
        }
    }

    private void OnShutdown(Entity<SetSelectorComponent> selector, ref ComponentShutdown args)
    {
        UI.CloseUi(selector.Owner, SetSelectorUIKey.Key);
    }
}
