// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.Popups;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.SS220.DragonOrders;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server.SS220.DragonOrders;

public sealed partial class DragonOrdersSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    // Derived reverse index for directed damage/termination events.
    // DragonOrdersComponent.GuardTarget is the authoritative order.
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _guardingDragons = [];

    /// <summary>
    /// Blackboard key with the dragon a brood member obeys. DragonCarpCompound checks it to switch to DragonBroodCompound.
    /// </summary>
    public const string BroodDragonKey = "BroodDragon";

    /// <summary>
    /// Blackboard key with the Destroy order target, read by the DragonBroodDestroyTarget utility query.
    /// </summary>
    public const string DestroyTargetKey = "DestroyTarget";

    /// <summary>
    /// Blackboard key with whoever last hurt the guarded entity, read by the DragonBroodAggressors utility query.
    /// </summary>
    public const string GuardAggressorKey = "GuardAggressor";

    /// <summary>
    /// Blackboard key with whoever last hurt this brood member, read by the DragonBroodAggressors utility query.
    /// </summary>
    public const string SelfAggressorKey = "SelfAggressor";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DragonOrdersComponent, MapInitEvent>(OnDragonMapInit);
        SubscribeLocalEvent<DragonOrdersComponent, ComponentShutdown>(OnDragonShutdown);
        SubscribeLocalEvent<DragonOrdersComponent, DragonOrderActionEvent>(OnOrderAction);
        SubscribeLocalEvent<DragonBroodComponent, MapInitEvent>(OnBroodMapInit);
        SubscribeLocalEvent<DragonBroodComponent, ComponentShutdown>(OnBroodShutdown);
        SubscribeLocalEvent<DragonBroodComponent, DamageChangedEvent>(OnBroodDamaged);
        SubscribeLocalEvent<DragonGuardedComponent, DamageChangedEvent>(OnGuardedDamaged);
        SubscribeLocalEvent<DragonGuardedComponent, EntityTerminatingEvent>(OnGuardedTerminating);
        SubscribeLocalEvent<DragonDestroyTargetComponent, MobStateChangedEvent>(OnDestroyTargetStateChanged);
        SubscribeLocalEvent<DragonDestroyTargetComponent, EntityTerminatingEvent>(OnDestroyTargetTerminating);
    }

    public override void Shutdown()
    {
        _guardingDragons.Clear();
        base.Shutdown();
    }

    private void OnDragonMapInit(Entity<DragonOrdersComponent> dragon, ref MapInitEvent args)
    {
        foreach (var action in dragon.Comp.Actions)
        {
            if (_actions.AddAction(dragon, action) is { } grantedAction)
                dragon.Comp.GrantedActions.Add(grantedAction);
        }

        if (dragon.Comp.GuardTarget is { } guard &&
            (guard == dragon.Owner || TerminatingOrDeleted(guard) || EntityManager.IsQueuedForDeletion(guard)))
        {
            dragon.Comp.GuardTarget = null;
        }

        StartGuarding(dragon, dragon.Comp.GuardTarget ?? dragon.Owner);
        if (dragon.Comp.DestroyTarget is { } target)
        {
            dragon.Comp.DestroyTarget = null;
            SetDestroyTarget(dragon, target);
        }

        // A preassigned brood can initialize before its owner when a map is loaded.
        foreach (var member in dragon.Comp.Brood)
        {
            if (TryComp<HTNComponent>(member, out var htn))
                ApplyOrders((member, htn), dragon);
        }
    }

    private void OnDragonShutdown(Entity<DragonOrdersComponent> dragon, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(dragon))
        {
            foreach (var action in dragon.Comp.GrantedActions)
                _actions.RemoveAction(dragon.Owner, action);
        }

        dragon.Comp.GrantedActions.Clear();
        StopGuarding(dragon, dragon.Comp.GuardTarget ?? dragon.Owner);
        SetDestroyTarget(dragon, null);

        foreach (var member in dragon.Comp.Brood.ToArray())
        {
            if (!TryComp<DragonBroodComponent>(member, out var brood) || brood.Dragon != dragon.Owner)
                continue;

            DetachBrood((member, brood));
        }

        dragon.Comp.Brood.Clear();
    }

    private void OnOrderAction(Entity<DragonOrdersComponent> dragon, ref DragonOrderActionEvent args)
    {
        if (args.Handled)
            return;

        var target = args.Target;
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return;

        if (!_examine.InRangeUnOccluded(dragon, target))
        {
            _popup.PopupEntity(Loc.GetString("dragon-order-not-visible-popup"), dragon, dragon);
            return;
        }

        if (args.Type == DragonOrderType.Destroy && (target == dragon.Owner || _faction.IsEntityFriendly(dragon.Owner, target)))
        {
            _popup.PopupEntity(Loc.GetString("dragon-order-destroy-friendly-popup"), dragon, dragon);
            return;
        }

        if (args.Type == DragonOrderType.Destroy && _mobState.IsDead(target))
            return;

        args.Handled = true;

        if (args.Type == DragonOrderType.Destroy)
        {
            SetDestroyTarget(dragon, target);
        }
        else
        {
            SetDestroyTarget(dragon, null);
            SetGuardTarget(dragon, target);
        }

        var targetName = Identity.Entity(target, EntityManager);
        string dragonPopup;
        string broodPopup;

        if (args.Type == DragonOrderType.Destroy)
        {
            dragonPopup = Loc.GetString("dragon-order-destroy-popup", ("target", targetName));
            broodPopup = Loc.GetString("dragon-order-brood-destroy-popup", ("target", targetName));
        }
        else if (target == dragon.Owner)
        {
            dragonPopup = Loc.GetString("dragon-order-guard-self-popup");
            broodPopup = Loc.GetString("dragon-order-brood-guard-dragon-popup");
        }
        else
        {
            dragonPopup = Loc.GetString("dragon-order-guard-popup", ("target", targetName));
            broodPopup = Loc.GetString("dragon-order-brood-guard-popup", ("target", targetName));
        }

        if (CommandBrood(dragon, broodPopup) == 0)
        {
            _popup.PopupEntity(Loc.GetString("dragon-order-no-brood-popup"), dragon, dragon);
            return;
        }

        _popup.PopupEntity(dragonPopup, dragon, dragon);
    }

    private void OnBroodMapInit(Entity<DragonBroodComponent> member, ref MapInitEvent args)
    {
        if (member.Comp.Dragon is { } owner)
        {
            if (TryComp<DragonOrdersComponent>(owner, out var orders) &&
                !TerminatingOrDeleted(owner))
            {
                orders.Brood.Add(member.Owner);
                if (TryComp<HTNComponent>(member, out var htn))
                    ApplyOrders((member, htn), (owner, orders));

                return;
            }

            SetBroodOwner(member, null);
        }

        var memberCoords = _transform.GetMapCoordinates(member);
        EntityUid? nearest = null;
        var nearestDistanceSquared = float.MaxValue;

        var query = EntityQueryEnumerator<DragonOrdersComponent, TransformComponent>();
        while (query.MoveNext(out var dragon, out var orders, out var xform))
        {
            var dragonCoords = _transform.GetMapCoordinates(dragon, xform);
            if (dragonCoords.MapId != memberCoords.MapId || _mobState.IsDead(dragon))
                continue;

            var distanceSquared = (dragonCoords.Position - memberCoords.Position).LengthSquared();
            if (distanceSquared > orders.AdoptRange * orders.AdoptRange || distanceSquared >= nearestDistanceSquared)
                continue;

            nearest = dragon;
            nearestDistanceSquared = distanceSquared;
        }

        if (nearest != null)
            AddToBrood(nearest.Value, member);
    }

    private void OnBroodShutdown(Entity<DragonBroodComponent> member, ref ComponentShutdown args)
    {
        if (member.Comp.Dragon != null)
            DetachBrood(member);
    }

    private void DetachBrood(Entity<DragonBroodComponent> member)
    {
        SetBroodOwner(member, null);

        if (TerminatingOrDeleted(member) || !TryComp<HTNComponent>(member, out var htn))
            return;

        StopPlan(htn);
        htn.Blackboard.Remove<EntityUid>(BroodDragonKey);
        htn.Blackboard.Remove<EntityCoordinates>(NPCBlackboard.FollowTarget);
        htn.Blackboard.Remove<EntityUid>(DestroyTargetKey);
        htn.Blackboard.Remove<EntityUid>(GuardAggressorKey);
        _htn.Replan(htn);
    }

    /// <summary>
    /// Updates the member's authoritative owner and the owner's derived member index together.
    /// </summary>
    private void SetBroodOwner(Entity<DragonBroodComponent> member, EntityUid? owner)
    {
        if (member.Comp.Dragon is { } previous &&
            TryComp<DragonOrdersComponent>(previous, out var oldOrders))
        {
            oldOrders.Brood.Remove(member.Owner);
        }

        member.Comp.Dragon = owner;
        if (owner is { } dragon && TryComp<DragonOrdersComponent>(dragon, out var newOrders))
            newOrders.Brood.Add(member.Owner);
    }

    private void OnBroodDamaged(Entity<DragonBroodComponent> member, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased ||
            args.Origin is not { } aggressor ||
            aggressor == member.Owner ||
            _faction.IsEntityFriendly(member.Owner, aggressor) ||
            !TryComp<HTNComponent>(member, out var htn))
        {
            return;
        }

        if (htn.Blackboard.TryGetValue<EntityCoordinates>(NPCBlackboard.FollowTarget, out var guarded, EntityManager) &&
            guarded.EntityId == aggressor)
        {
            return;
        }

        htn.Blackboard.SetValue(SelfAggressorKey, aggressor);
    }

    private void OnGuardedDamaged(Entity<DragonGuardedComponent> guarded, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } aggressor || aggressor == guarded.Owner)
            return;

        if (!_guardingDragons.TryGetValue(guarded.Owner, out var dragons))
            return;

        foreach (var dragon in dragons)
        {
            if (!TryComp<DragonOrdersComponent>(dragon, out var orders) || TerminatingOrDeleted(dragon))
                continue;

            // The index only routes the event; the actual order always belongs to the dragon.
            if ((orders.GuardTarget ?? dragon) != guarded.Owner)
                continue;

            if (aggressor == dragon || _faction.IsEntityFriendly(dragon, aggressor))
                continue;

            foreach (var member in orders.Brood)
            {
                if (!TryComp<DragonBroodComponent>(member, out var brood) || brood.Dragon != dragon)
                    continue;

                if (TerminatingOrDeleted(member) || MetaData(member).EntityPaused)
                    continue;

                if (TryComp<HTNComponent>(member, out var htn))
                    htn.Blackboard.SetValue(GuardAggressorKey, aggressor);
            }
        }
    }

    private void OnGuardedTerminating(Entity<DragonGuardedComponent> guarded, ref EntityTerminatingEvent args)
    {
        // Remove the reverse entry before redirecting owners to themselves.
        if (!_guardingDragons.Remove(guarded.Owner, out var dragons))
            return;

        foreach (var dragon in dragons)
        {
            if (dragon == guarded.Owner || TerminatingOrDeleted(dragon))
                continue;

            if (!TryComp<DragonOrdersComponent>(dragon, out var orders) || orders.GuardTarget != guarded.Owner)
                continue;

            orders.GuardTarget = null;
            StartGuarding(dragon, dragon);
            CommandBrood((dragon, orders), Loc.GetString("dragon-order-brood-guard-lost-popup"));
            _popup.PopupEntity(Loc.GetString("dragon-order-guard-lost-popup"), dragon, dragon);
        }
    }

    /// <summary>
    /// Makes the entity a member of the dragon's brood, following the dragon's current orders.
    /// Does nothing if the dragon can't give orders or the entity has no HTN.
    /// </summary>
    public void AddToBrood(EntityUid dragon, EntityUid member)
    {
        if (!TryComp<DragonOrdersComponent>(dragon, out var orders) || !TryComp<HTNComponent>(member, out var htn))
            return;

        var brood = EnsureComp<DragonBroodComponent>(member);
        SetBroodOwner((member, brood), dragon);
        ApplyOrders((member, htn), (dragon, orders));
    }

    private void SetDestroyTarget(Entity<DragonOrdersComponent> dragon, EntityUid? target)
    {
        if (dragon.Comp.DestroyTarget is { } previous &&
            !TerminatingOrDeleted(previous) &&
            TryComp<DragonDestroyTargetComponent>(previous, out var marker))
        {
            marker.Dragons.Remove(dragon);
            if (marker.Dragons.Count == 0)
                RemComp(previous, marker);
        }

        dragon.Comp.DestroyTarget = null;

        if (target is not { } next || TerminatingOrDeleted(next) || _mobState.IsDead(next))
            return;

        dragon.Comp.DestroyTarget = next;
        EnsureComp<DragonDestroyTargetComponent>(next).Dragons.Add(dragon);
    }

    private void OnDestroyTargetStateChanged(EntityUid uid, DragonDestroyTargetComponent marker, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        FinishDestroyOrders(uid, marker);
        RemComp(uid, marker);
    }

    private void OnDestroyTargetTerminating(Entity<DragonDestroyTargetComponent> target, ref EntityTerminatingEvent args)
    {
        FinishDestroyOrders(target, target.Comp);
    }

    /// <summary>
    /// Ends the order permanently when the target dies or is removed. Later revival is not a new order.
    /// </summary>
    private void FinishDestroyOrders(EntityUid target, DragonDestroyTargetComponent marker)
    {
        foreach (var dragon in marker.Dragons)
        {
            if (!TryComp<DragonOrdersComponent>(dragon, out var orders) || orders.DestroyTarget != target)
                continue;

            orders.DestroyTarget = null;
            foreach (var member in orders.Brood)
            {
                if (!TryComp<DragonBroodComponent>(member, out var brood) || brood.Dragon != dragon)
                    continue;

                if (TerminatingOrDeleted(member) || !TryComp<HTNComponent>(member, out var htn))
                    continue;

                StopPlan(htn);
                htn.Blackboard.Remove<EntityUid>(DestroyTargetKey);
                _htn.Replan(htn);
            }
        }

        marker.Dragons.Clear();
    }

    private void SetGuardTarget(Entity<DragonOrdersComponent> dragon, EntityUid target)
    {
        var current = dragon.Comp.GuardTarget ?? dragon.Owner;
        if (current == target)
        {
            StartGuarding(dragon, target);
            return;
        }

        StopGuarding(dragon, current);
        dragon.Comp.GuardTarget = target == dragon.Owner ? null : target;
        StartGuarding(dragon, target);
    }

    private void StartGuarding(EntityUid dragon, EntityUid guarded)
    {
        if (TerminatingOrDeleted(guarded))
            return;

        if (!_guardingDragons.TryGetValue(guarded, out var dragons))
        {
            dragons = [];
            _guardingDragons.Add(guarded, dragons);
        }

        dragons.Add(dragon);
        EnsureComp<DragonGuardedComponent>(guarded);
    }

    private void StopGuarding(EntityUid dragon, EntityUid guarded)
    {
        if (!_guardingDragons.TryGetValue(guarded, out var dragons))
            return;

        dragons.Remove(dragon);
        if (dragons.Count != 0)
            return;

        _guardingDragons.Remove(guarded);

        if (!TerminatingOrDeleted(guarded))
            RemComp<DragonGuardedComponent>(guarded);
    }

    private bool HasLivingDragon(DragonBroodComponent brood)
    {
        return brood.Dragon is { } dragon && !TerminatingOrDeleted(dragon) && !_mobState.IsDead(dragon);
    }

    /// <summary>
    /// Applies the dragon's current orders to its brood, adopting nearby brood without a living dragon.
    /// The <paramref name="broodPopup"/> is shown to player-controlled members, since orders only drive the NPC.
    /// </summary>
    /// <returns>How many living brood members got the orders.</returns>
    private int CommandBrood(Entity<DragonOrdersComponent> dragon, string broodPopup)
    {
        var dragonCoords = _transform.GetMapCoordinates(dragon);
        var count = 0;

        // Find only nearby unowned brood. The exact coordinate check keeps the original adopt radius.
        if (dragon.Comp.AdoptRange >= 0f)
        {
            foreach (var member in _lookup.GetEntitiesInRange<DragonBroodComponent>(
                         dragonCoords, Math.Max(0.01f, dragon.Comp.AdoptRange)))
            {
                if (member.Comp.Dragon == dragon.Owner || HasLivingDragon(member.Comp))
                    continue;

                if (TerminatingOrDeleted(member) || MetaData(member).EntityPaused)
                    continue;

                if (!TryComp<HTNComponent>(member, out _) ||
                    !_transform.GetMapCoordinates(member).InRange(dragonCoords, dragon.Comp.AdoptRange))
                {
                    continue;
                }

                SetBroodOwner(member, dragon.Owner);
            }
        }

        // Already-owned brood may be on another grid or paused, so they use the owner index instead.
        foreach (var member in dragon.Comp.Brood.ToArray())
        {
            if (!TryComp<DragonBroodComponent>(member, out var brood) || brood.Dragon != dragon.Owner)
                continue;

            if (TerminatingOrDeleted(member) || !TryComp<HTNComponent>(member, out var htn))
                continue;

            ApplyOrders((member, htn), dragon);

            if (MetaData(member).EntityPaused || _mobState.IsDead(member))
                continue;

            count++;

            if (HasComp<ActorComponent>(member))
                _popup.PopupEntity(broodPopup, member, member, PopupType.Medium);
        }

        return count;
    }

    private void StopPlan(HTNComponent htn)
    {
        htn.PlanningToken?.Cancel();
        htn.PlanningToken = null;
        htn.PlanningJob = null;

        if (htn.Plan == null)
            return;

        _htn.ShutdownTask(htn.Plan.CurrentOperator, htn.Blackboard, HTNOperatorStatus.Failed);
        _htn.ShutdownPlan(htn);
    }

    private void ApplyOrders(Entity<HTNComponent> member, Entity<DragonOrdersComponent> dragon)
    {
        StopPlan(member.Comp);

        var blackboard = member.Comp.Blackboard;
        blackboard.SetValue(BroodDragonKey, dragon.Owner);
        var guardTarget = dragon.Comp.GuardTarget ?? dragon.Owner;
        blackboard.SetValue(NPCBlackboard.FollowTarget, new EntityCoordinates(guardTarget, Vector2.Zero));
        blackboard.Remove<EntityUid>(GuardAggressorKey);
        if (blackboard.TryGetValue<EntityUid>(SelfAggressorKey, out var aggressor, EntityManager) && aggressor == guardTarget)
            blackboard.Remove<EntityUid>(SelfAggressorKey);

        if (dragon.Comp.DestroyTarget is { } target && !TerminatingOrDeleted(target))
            blackboard.SetValue(DestroyTargetKey, target);
        else
            blackboard.Remove<EntityUid>(DestroyTargetKey);

        _htn.Replan(member.Comp);
    }
}
