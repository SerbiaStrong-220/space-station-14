// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Revenant.Components;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private QuickDialogSystem _socialDialog = default!;
    [Dependency] private IAdminLogManager _socialLogs = default!;
    [Dependency] private ActionBlockerSystem _socialBlocker = default!;
    [Dependency] private SharedActionsSystem _socialActions = default!;

    private const float SocialRange = 7f;
    private static readonly TimeSpan SocialDialogInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SocialDialogTimeout = TimeSpan.FromSeconds(30);

    // Keep ownership/rate limits across body changes without retaining disconnected sessions.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ICommonSession, SocialDialogState> _socialDialogs = new();

    private sealed class SocialDialogState
    {
        public object? PendingToken;
        public TimeSpan NextOpen;
    }

    private bool TryBeginSocialDialog(EntityUid uid, ICommonSession session, out object token)
    {
        var state = _socialDialogs.GetValue(session, static _ => new SocialDialogState());
        token = default!;
        var now = _horrorTiming.RealTime;
        if (now < state.NextOpen)
            return false;

        state.NextOpen = now + SocialDialogInterval;
        if (state.PendingToken != null)
        {
            _popup.PopupEntity(Loc.GetString("revenant-social-dialog-pending"), uid, uid);
            return false;
        }

        token = new object();
        state.PendingToken = token;
        return true;
    }

    // Consume this exact dialog once; stale callbacks cannot close a newer dialog or apply its effects.
    private bool FinishSocialDialog(ICommonSession session, object token)
    {
        if (!_socialDialogs.TryGetValue(session, out var state) || !ReferenceEquals(state.PendingToken, token))
            return false;

        state.PendingToken = null;
        return true;
    }

    private void InitializeSocialAbilities()
    {
        InitializeWhisper();
        InitializeBloodWriting();
    }

    /// <summary>
    /// Completes a successful asynchronous action without repeating its input event.
    /// </summary>
    private void CompleteSocialAction(EntityUid uid, EntityUid action)
    {
        _socialActions.StartUseDelay(action);
        var performed = new ActionPerformedEvent(uid);
        RaiseLocalEvent(action, ref performed);
    }

    /// <summary>
    /// Revalidates identity, action ownership and ability restrictions after user input.
    /// </summary>
    private bool CanContinueSocialAction<TEvent>(EntityUid uid, EntityUid action, ICommonSession session,
        FixedPoint2 cost, out RevenantComponent component) where TEvent : BaseActionEvent
    {
        component = default!;
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
            !TryComp<RevenantComponent>(uid, out var revenant))
            return false;

        component = revenant;
        if (session.Status != SessionStatus.InGame || session.AttachedEntity != uid ||
            !TryComp<ActorComponent>(uid, out var actor) || actor.PlayerSession != session || !_mobState.IsAlive(uid))
            return false;

        if (TerminatingOrDeleted(action) || EntityManager.IsQueuedForDeletion(action) ||
            !TryComp<ActionComponent>(action, out var actionComponent))
            return false;

        if (actionComponent.AttachedEntity != uid || !actionComponent.Enabled ||
            _socialActions.IsCooldownActive(actionComponent) || _socialActions.GetEvent(action) is not TEvent)
            return false;

        if (_revenantContainers.IsEntityInContainer(uid) || !_socialBlocker.CanInteract(uid, null))
            return false;

        foreach (var granted in _socialActions.GetActions(uid))
        {
            if (granted.Owner == action)
                return CanUseAbility(uid, component, cost);
        }

        return false;
    }

    private bool SocialPointReachable(EntityUid uid, EntityCoordinates coordinates, EntityUid? target = null)
    {
        var source = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        return SocialPointReachable(source, coordinates, ent => ent == uid || ent == target);
    }

    private bool SocialPointReachable(MapCoordinates source, EntityCoordinates coordinates,
        SharedInteractionSystem.Ignored predicate)
    {
        if (!coordinates.IsValid(EntityManager))
            return false;

        var destination = _transformSystem.ToMapCoordinates(coordinates);
        if (source.MapId == MapId.Nullspace || source.MapId != destination.MapId ||
            !float.IsFinite(source.Position.X) || !float.IsFinite(source.Position.Y) ||
            !float.IsFinite(destination.Position.X) || !float.IsFinite(destination.Position.Y))
            return false;

        return _interact.InRangeUnobstructed(source, destination, SocialRange, predicate: predicate, checkAccess: true);
    }
}
