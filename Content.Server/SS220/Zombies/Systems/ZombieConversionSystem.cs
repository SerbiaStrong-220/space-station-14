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
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Zombies.Systems;

public sealed partial class ZombieConversionSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ZombieSystem _zombies = default!;

    private static readonly SoundSpecifier ConversionSound = new SoundPathSpecifier("/Audio/SS220/Effects/zombie_conversion.ogg");
    private static readonly AudioParams ConversionSoundParams = AudioParams.Default.WithVolume(-6f).WithMaxDistance(15f);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZombieComponent, ComponentStartup>(OnZombieStartup);
        SubscribeLocalEvent<ZombieComponent, ComponentRemove>(OnZombieRemove);
        SubscribeLocalEvent<ZombieConversionComponent, ComponentShutdown>(OnConversionShutdown);
        SubscribeLocalEvent<ZombieConversionComponent, ZombieConvertActionEvent>(OnConvertAction);
        SubscribeLocalEvent<ZombieConversionTargetComponent, DoAfterAttemptEvent<ZombieConvertDoAfterEvent>>(OnConvertAttempt);
        SubscribeLocalEvent<ZombieConversionTargetComponent, ZombieConvertDoAfterEvent>(OnConvertFinished);
        SubscribeLocalEvent<ZombieConversionTargetComponent, ComponentShutdown>(OnTargetShutdown);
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
        ReleaseActorConversion(ent.Comp);

        if (TerminatingOrDeleted(ent.Owner) || ent.Comp.Action is not { } action)
            return;

        _actions.RemoveAction(action);
        QueueDel(action);
    }

    private bool IsReserved(DoAfterId? id, ZombieConvertDoAfterEvent? ev)
    {
        return ev != null && (id == null || _doAfter.IsRunningEvent(id.Value, ev));
    }

    private static void ClearActorConversion(ZombieConversionComponent actor)
    {
        actor.ActiveConversion = null;
        actor.ActiveConversionEvent = null;
        actor.ActiveTarget = null;
    }

    private void ReleaseActorConversion(ZombieConversionComponent actor)
    {
        var ev = actor.ActiveConversionEvent;
        var id = actor.ActiveConversion;
        var target = actor.ActiveTarget;
        ClearActorConversion(actor);

        if (ev == null)
            return;

        if (id is { } runningId && _doAfter.IsRunningEvent(runningId, ev))
            _doAfter.Cancel(runningId);

        if (target is { } targetUid && !TerminatingOrDeleted(targetUid) &&
            TryComp<ZombieConversionTargetComponent>(targetUid, out var reservation) &&
            ReferenceEquals(reservation.ConversionEvent, ev))
        {
            RemComp(targetUid, reservation);
        }
    }

    private void OnTargetShutdown(Entity<ZombieConversionTargetComponent> ent, ref ComponentShutdown args)
    {
        var ev = ent.Comp.ConversionEvent;
        if (ev == null)
            return;

        var id = ent.Comp.DoAfter;
        ent.Comp.ConversionEvent = null;

        if (TryComp<ZombieConversionComponent>(ent.Comp.Performer, out var actor) &&
            ReferenceEquals(actor.ActiveConversionEvent, ev))
        {
            ClearActorConversion(actor);
        }

        if (id is { } runningId && _doAfter.IsRunningEvent(runningId, ev))
            _doAfter.Cancel(runningId);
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

        if (IsReserved(ent.Comp.ActiveConversion, ent.Comp.ActiveConversionEvent))
            return;

        // A stale local handle must not block a new use or cancel a reused native DoAfter ID.
        ReleaseActorConversion(ent.Comp);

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
            if (IsReserved(existing.DoAfter, existing.ConversionEvent))
            {
                _popup.PopupEntity(Loc.GetString("zombie-conversion-busy"), ent.Owner, ent.Owner);
                return;
            }

            RemComp(target, existing);
        }

        var ev = new ZombieConvertDoAfterEvent();
        var reservation = AddComp<ZombieConversionTargetComponent>(target);
        reservation.Performer = ent.Owner;
        reservation.ConversionEvent = ev;
        ent.Comp.ActiveConversionEvent = ev;
        ent.Comp.ActiveTarget = target;

        var doAfter = new DoAfterArgs(EntityManager, ent.Owner, ent.Comp.Delay, ev, target, target: target)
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
            if (ReferenceEquals(ent.Comp.ActiveConversionEvent, ev))
                ReleaseActorConversion(ent.Comp);

            return;
        }

        // An instant admin-configured DoAfter may already have completed.
        if (ReferenceEquals(ent.Comp.ActiveConversionEvent, ev) &&
            TryComp<ZombieConversionTargetComponent>(target, out var current) &&
            ReferenceEquals(current.ConversionEvent, ev))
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
        if (ent.Comp.Performer != user || !ReferenceEquals(ent.Comp.ConversionEvent, args.Event) ||
            !TryComp<ZombieConversionComponent>(user, out var conversion) ||
            !ReferenceEquals(conversion.ActiveConversionEvent, args.Event) ||
            conversion.ActiveTarget != ent.Owner || !CanConvert((user, conversion), ent.Owner))
            args.Cancel();
    }

    private void OnConvertFinished(Entity<ZombieConversionTargetComponent> ent, ref ZombieConvertDoAfterEvent args)
    {
        if (ent.Comp.Performer != args.User || args.Target != ent.Owner ||
            !ReferenceEquals(ent.Comp.ConversionEvent, args))
            return;

        // Completion owns this exact reservation; don't cancel or clear a newer conversion.
        ent.Comp.ConversionEvent = null;
        RemComp(ent.Owner, ent.Comp);

        if (!TryComp<ZombieConversionComponent>(args.User, out var conversion) ||
            !ReferenceEquals(conversion.ActiveConversionEvent, args) ||
            conversion.ActiveTarget != ent.Owner)
            return;

        ClearActorConversion(conversion);

        if (args.Cancelled || args.Handled)
            return;

        if (!TryComp<TargetActionComponent>(conversion.Action, out var action))
            return;

        if (!CanReach((args.User, conversion), ent.Owner, action.Range))
            return;

        _zombies.ZombifyEntity(ent.Owner);
        args.Handled = true;

        if (IsAvailable(ent.Owner) && HasComp<ZombieComponent>(ent.Owner))
            _audio.PlayPvs(ConversionSound, ent.Owner, ConversionSoundParams);
    }
}
