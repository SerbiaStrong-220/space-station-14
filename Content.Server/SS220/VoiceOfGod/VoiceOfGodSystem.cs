// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Magic;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.SS220.VoiceOfGod;

namespace Content.Server.SS220.VoiceOfGod;

public sealed partial class VoiceOfGodSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VoiceOfGodGrantComponent, UseInHandEvent>(OnUse, before: [typeof(SpellbookSystem)]);
        SubscribeLocalEvent<VoiceOfGodGrantComponent, SpellbookDoAfterEvent>(OnRead, before: [typeof(SpellbookSystem)]);
        SubscribeLocalEvent<VoiceOfGodGrantComponent, SpellbookLearnedEvent>(OnLearned);
        SubscribeLocalEvent<VoiceOfGodMindComponent, BeforeMindGotRemovedEvent>(OnMindRemoved);
        SubscribeLocalEvent<VoiceOfGodMindComponent, MindGotAddedEvent>(OnMindAdded);
        SubscribeLocalEvent<VoiceOfGodActionEvent>(OnAction);

        InitializeSpeech();
        InitializeEffects();
    }

    private void OnUse(Entity<VoiceOfGodGrantComponent> ent, ref UseInHandEvent args)
    {
        if (!args.Handled && !CanLearn(ent, args.User))
            args.Handled = true;
    }

    private void OnRead(Entity<VoiceOfGodGrantComponent> ent, ref SpellbookDoAfterEvent args)
    {
        if (!args.Cancelled && !args.Handled && !CanLearn(ent, args.Args.User))
            args.Handled = true;
    }

    private bool CanLearn(EntityUid book, EntityUid user)
    {
        if (EntityManager.IsQueuedForDeletion(book) || !_hands.IsHolding(user, book))
            return false;

        if (!IsValidBody(user) || !_mind.TryGetMind(user, out var mind, out var data) || data.CurrentEntity != user)
        {
            _popup.PopupEntity(Loc.GetString("voice-of-god-cannot-learn"), user, user);
            return false;
        }

        if (!TryComp<VoiceOfGodMindComponent>(mind, out var known) || !Exists(known.Action))
            return true;

        _popup.PopupEntity(Loc.GetString("voice-of-god-already-known"), user, user);
        return false;
    }

    private void OnLearned(Entity<VoiceOfGodGrantComponent> ent, ref SpellbookLearnedEvent args)
    {
        foreach (var action in _actions.GetActions(args.Reader))
        {
            if (action.Comp.Container != args.Mind || !HasComp<VoiceOfGodActionComponent>(action))
                continue;

            EnsureComp<VoiceOfGodMindComponent>(args.Mind).Action = action.Owner;
            _popup.PopupEntity(Loc.GetString("voice-of-god-learned"), args.Reader, args.Reader);
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(args.Reader)} learned Voice of God from {ToPrettyString(ent)}");
            QueueDel(ent);
            return;
        }
    }

    private void OnMindRemoved(Entity<VoiceOfGodMindComponent> ent, ref BeforeMindGotRemovedEvent args)
    {
        if (ent.Comp.Action is { } action && Exists(action))
            _ui.CloseUi((action, null), VoiceOfGodUiKey.Key);
    }

    private void OnMindAdded(Entity<VoiceOfGodMindComponent> ent, ref MindGotAddedEvent args)
    {
        // ActionContainerSystem already grants mind actions to bodies with an action container.
        var body = args.Container.Owner;
        if (!HasComp<HumanoidProfileComponent>(body) || HasComp<ActionsContainerComponent>(body))
            return;

        EnsureComp<ActionsContainerComponent>(body);
        _actions.GrantContainedActions(body, ent.Owner);
    }

    private void OnAction(VoiceOfGodActionEvent args)
    {
        if (args.Handled || !CanInvoke(args.Action, args.Performer))
            return;

        args.Handled = _ui.TryOpenUi((args.Action, null), VoiceOfGodUiKey.Key, args.Performer);
    }

    private bool IsValidBody(EntityUid user)
    {
        return !TerminatingOrDeleted(user) && !EntityManager.IsQueuedForDeletion(user) &&
               HasComp<HumanoidProfileComponent>(user) && _mobState.IsAlive(user);
    }

    private bool CanInvoke(EntityUid actionId, EntityUid user)
    {
        return IsValidBody(user) && !TerminatingOrDeleted(actionId) && !EntityManager.IsQueuedForDeletion(actionId) &&
               TryComp<ActionComponent>(actionId, out var action) && action.Enabled &&
               action.AttachedEntity == user && !_actions.IsCooldownActive(action) &&
               _mind.TryGetMind(user, out var mind, out var data) && data.CurrentEntity == user &&
               action.Container == mind && TryComp<VoiceOfGodMindComponent>(mind, out var voice) &&
               voice.Action == actionId && _actionBlocker.CanSpeak(user);
    }
}
