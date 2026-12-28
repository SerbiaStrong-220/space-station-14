// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Actions;
using Content.Server.SS220.Zombies.Components;
using Content.Server.Zombies;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.SS220.Zombies.Events;
using Content.Shared.Zombies;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Zombies.Systems;

public sealed partial class ZombieConversionSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ZombieSystem _zombies = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZombieComponent, ComponentStartup>(OnZombieStartup);
        SubscribeLocalEvent<ZombieComponent, ComponentRemove>(OnZombieRemove);
        SubscribeLocalEvent<ZombieConversionComponent, ComponentShutdown>(OnConversionShutdown);
        SubscribeLocalEvent<ZombieConversionComponent, ZombieConvertActionEvent>(OnConvertAction);
        SubscribeLocalEvent<ZombieConversionTargetComponent, DoAfterAttemptEvent<ZombieConvertDoAfterEvent>>(OnConvertAttempt);
        SubscribeLocalEvent<ZombieConversionTargetComponent, ZombieConvertDoAfterEvent>(OnConvertFinished);
    }

    private void OnZombieStartup(Entity<ZombieComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<NonSpreaderZombieComponent>(ent))
            return;

        var conversion = EnsureComp<ZombieConversionComponent>(ent);
        _actions.AddAction(ent, ref conversion.Action, conversion.ActionPrototype);
    }

    private void OnZombieRemove(Entity<ZombieComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            RemComp<ZombieConversionComponent>(ent);
    }

    private void OnConversionShutdown(Entity<ZombieConversionComponent> ent, ref ComponentShutdown args)
    {
        if (_doAfter.IsRunning(ent.Comp.ActiveConversion))
            _doAfter.Cancel(ent.Comp.ActiveConversion);

        if (TerminatingOrDeleted(ent.Owner) || ent.Comp.Action is not { } action)
            return;

        _actions.RemoveAction(action);
        QueueDel(action);
    }

    private bool CanConvert(Entity<ZombieConversionComponent> user, EntityUid target)
    {
        if (user.Owner == target || !IsAvailable(user.Owner) || !IsAvailable(target))
            return false;

        if (!TryComp<ZombieComponent>(user, out var zombie) || zombie.LifeStage != ComponentLifeStage.Running)
            return false;

        if (HasComp<NonSpreaderZombieComponent>(user))
            return false;

        if (!_mobState.IsAlive(user.Owner))
            return false;

        if (!_mobState.IsIncapacitated(target))
            return false;

        if (HasComp<ZombieComponent>(target) || HasComp<ZombieImmuneComponent>(target))
            return false;

        if (!HasComp<PendingZombieComponent>(target) || !_zombies.HasZombifyableTag(target))
            return false;

        if (_containers.IsEntityInContainer(user.Owner) || _containers.IsEntityInContainer(target))
            return false;

        return true;
    }

    private bool IsAvailable(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    }

    private bool CanReach(Entity<ZombieConversionComponent> user, EntityUid target, float range)
    {
        return CanConvert(user, target) &&
               _actionBlocker.CanInteract(user.Owner, target) &&
               _interaction.InRangeAndAccessible(user.Owner, target, range);
    }

    private void OnConvertAction(Entity<ZombieConversionComponent> ent, ref ZombieConvertActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || args.Action.Owner != ent.Comp.Action)
            return;

        if (_doAfter.IsRunning(ent.Comp.ActiveConversion))
            return;

        if (!TryComp<TargetActionComponent>(args.Action.Owner, out var action))
            return;

        var target = args.Target;
        if (!CanReach(ent, target, action.Range))
        {
            _popup.PopupEntity(Loc.GetString("zombie-conversion-invalid"), ent.Owner, ent.Owner);
            return;
        }

        if (TryComp<ZombieConversionTargetComponent>(target, out var existing))
        {
            if (_doAfter.IsRunning(existing.DoAfter))
            {
                _popup.PopupEntity(Loc.GetString("zombie-conversion-busy"), ent.Owner, ent.Owner);
                return;
            }

            RemComp(target, existing);
        }

        var reservation = AddComp<ZombieConversionTargetComponent>(target);
        reservation.Performer = ent.Owner;

        var doAfter = new DoAfterArgs(EntityManager, ent.Owner, ent.Comp.Delay, new ZombieConvertDoAfterEvent(), target, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = action.Range,
            NeedHand = false,
            Hidden = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter, out var id))
        {
            RemComp(target, reservation);
            return;
        }

        // An instant admin-configured DoAfter may already have completed.
        if (HasComp<ZombieConversionTargetComponent>(target))
        {
            reservation.DoAfter = id;
            ent.Comp.ActiveConversion = id;
            var userName = Identity.Name(ent.Owner, EntityManager);
            var targetName = Identity.Name(target, EntityManager);
            _popup.PopupEntity(Loc.GetString("zombie-conversion-start", ("user", userName), ("target", targetName)), target, PopupType.MediumCaution);
        }

        args.Handled = true;
    }

    private void OnConvertAttempt(Entity<ZombieConversionTargetComponent> ent, ref DoAfterAttemptEvent<ZombieConvertDoAfterEvent> args)
    {
        var user = args.DoAfter.Args.User;
        if (ent.Comp.Performer != user ||
            !TryComp<ZombieConversionComponent>(user, out var conversion) ||
            !CanConvert((user, conversion), ent.Owner))
            args.Cancel();
    }

    private void OnConvertFinished(Entity<ZombieConversionTargetComponent> ent, ref ZombieConvertDoAfterEvent args)
    {
        if (ent.Comp.Performer != args.User || args.Target != ent.Owner)
            return;

        RemComp(ent.Owner, ent.Comp);

        if (!TryComp<ZombieConversionComponent>(args.User, out var conversion))
            return;

        conversion.ActiveConversion = null;

        if (args.Cancelled || args.Handled)
            return;

        if (!TryComp<TargetActionComponent>(conversion.Action, out var action))
            return;

        if (!CanReach((args.User, conversion), ent.Owner, action.Range))
            return;

        _zombies.ZombifyEntity(ent.Owner);
        args.Handled = true;
    }
}
