// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Revenant.EntitySystems;
using Content.Server.SS220.Hallucination;
using Content.Shared.Actions.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Bible;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Revenant;

/// <summary>
/// Holy and saline puddles disrupt spirits without changing the collision masks of ordinary ghosts.
/// During dormancy the original revenant remains inside its physical residue, retaining its mind and shop.
/// </summary>
public sealed partial class RevenantCounterplaySystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PhysicsSystem _physics = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private RevenantSystem _revenant = default!;
    [Dependency] private HallucinationSystem _hallucinations = default!;

    private static readonly EntProtoId ResiduePrototype = "RevenantDormantEctoplasm";
    private static readonly TimeSpan WardInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan WardSuppression = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ExorcismSuppression = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RecoveryDuration = TimeSpan.FromSeconds(60);
    private const float WardRadius = 0.6f;
    private const float MaxExorcismRadius = 5f;
    private const int MinimumHoly = 3;
    private const int MinimumSalt = 5;
    private static readonly ProtoId<ReagentPrototype> Holywater = "Holywater";
    private static readonly ProtoId<ReagentPrototype> Salt = "TableSalt";
    private static readonly ProtoId<ReagentPrototype> Saline = "Saline";
    private const string PuddleSolution = "puddle";
    private const string Corporeal = "Corporeal";
    private const string DormantContainer = "revenant-dormant";

    private readonly HashSet<Entity<PuddleComponent>> _wardBuffer = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RevenantComponent, ComponentShutdown>(OnRevenantShutdown);
        SubscribeLocalEvent<RevenantCounterplayComponent, HallucinationSourceAttemptEvent>(OnAuraAttempt);
        SubscribeLocalEvent<RevenantResidueComponent, ComponentShutdown>(OnResidueShutdown);
        SubscribeLocalEvent<RevenantResidueComponent, ContainerGettingInsertedAttemptEvent>(OnResidueInsertAttempt);
        SubscribeLocalEvent<ExorcismPerformedEvent>(OnExorcism);
    }

    private void OnRevenantShutdown(Entity<RevenantComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<RevenantCounterplayComponent>(ent, out var state))
        {
            state.AuraUntil = TimeSpan.Zero;
            if (state.Residue is { } residue && !TerminatingOrDeleted(residue))
                QueueDel(residue);
        }

        if (!TerminatingOrDeleted(ent) && TryComp<HallucinationSourceComponent>(ent.Owner, out var source) && source.IsActive)
            _hallucinations.SetHallucinationSourceActiveFlag((ent.Owner, source), false);
    }

    /// <summary>
    /// Forget qualifying aura time when corporeality ends, including forced removal.
    /// </summary>
    public void ClearPassiveAura(EntityUid uid)
    {
        if (TryComp<RevenantCounterplayComponent>(uid, out var state))
            state.AuraUntil = TimeSpan.Zero;
    }

    private void OnAuraAttempt(Entity<RevenantCounterplayComponent> ent, ref HallucinationSourceAttemptEvent args)
    {
        if (!HasQualifyingAura(ent, ent.Comp) || IsSuppressed(ent))
            args.Cancelled = true;
    }

    /// <summary>
    /// Extends only qualifying reveal time, just as ordinary paid reveals accumulate corporeality.
    /// Free manifestation and holy suppression never extend this aura.
    /// </summary>
    public void ExtendPassiveAura(EntityUid uid, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero || !TryComp<RevenantCounterplayComponent>(uid, out var state))
            return;

        var now = _timing.CurTime;
        state.AuraUntil = (state.AuraUntil > now ? state.AuraUntil : now) + duration;
        RefreshPassiveAura(uid, state);
    }

    private bool HasQualifyingAura(EntityUid uid, RevenantCounterplayComponent state)
    {
        return state.AuraUntil > _timing.CurTime && HasComp<RevenantComponent>(uid) &&
               HasComp<CorporealComponent>(uid) && state.Residue == null;
    }

    private void RefreshPassiveAura(EntityUid uid, RevenantCounterplayComponent state)
    {
        if (!TryComp<HallucinationSourceComponent>(uid, out var source))
            return;

        // Ward checks already happened in the cast or ward pulse. The attempt event also
        // revalidates the ward before each actual hallucination pulse.
        var active = HasQualifyingAura(uid, state) && state.SuppressedUntil <= _timing.CurTime;
        if (source.IsActive != active)
            _hallucinations.SetHallucinationSourceActiveFlag((uid, source), active);
    }

    /// <summary>
    /// A dormant spirit cannot act, suffer further essence damage, chill the environment or regenerate.
    /// </summary>
    public bool IsDormant(EntityUid uid)
    {
        return TryComp<RevenantCounterplayComponent>(uid, out var state) && state.Residue != null;
    }

    /// <summary>
    /// Revalidate suppression on the server at ability/harvest execution, including a ward entered since the last pulse.
    /// </summary>
    public bool IsSuppressed(EntityUid uid)
    {
        if (TryComp<RevenantCounterplayComponent>(uid, out var state) &&
            (state.Residue != null || state.SuppressedUntil > _timing.CurTime))
            return true;

        return HasWard(uid);
    }

    private bool HasWard(EntityUid uid, bool holyOnly = false)
    {
        if (TerminatingOrDeleted(uid) || !TryComp(uid, out TransformComponent? xform))
            return false;

        _wardBuffer.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, WardRadius, _wardBuffer);
        foreach (var puddle in _wardBuffer)
        {
            if (!_solutions.TryGetSolution(puddle.Owner, PuddleSolution, out _, out var solution))
                continue;

            if (solution.GetTotalPrototypeQuantity(Holywater) < MinimumHoly &&
                (holyOnly || SaltAmount(solution) < MinimumSalt))
                continue;

            _wardBuffer.Clear();
            return true;
        }

        _wardBuffer.Clear();
        return false;
    }

    // The existing chemistry reaction converts salt and water into Saline. Count both forms.
    private static FixedPoint2 SaltAmount(Solution solution)
    {
        return solution.GetTotalPrototypeQuantity(Salt) + solution.GetTotalPrototypeQuantity(Saline);
    }

    /// <summary>
    /// Defile removes only consecrating reagents from reachable puddles. Other reagents are preserved.
    /// </summary>
    public bool TryDispelWards(EntityUid uid, float radius)
    {
        var changed = false;
        // A separate snapshot is intentional: removing a solution can raise other events.
        foreach (var puddle in _lookup.GetEntitiesInRange<PuddleComponent>(Transform(uid).Coordinates, radius))
        {
            if (!_interaction.InRangeUnobstructed(uid, puddle.Owner, radius) ||
                !_solutions.TryGetSolution(puddle.Owner, PuddleSolution, out var solutionEntity, out var solution))
                continue;

            var holy = solution.GetTotalPrototypeQuantity(Holywater);
            var salt = solution.GetTotalPrototypeQuantity(Salt);
            var saline = solution.GetTotalPrototypeQuantity(Saline);

            if (holy >= MinimumHoly)
                changed |= _solutions.RemoveReagent(solutionEntity.Value, Holywater.Id, holy) > FixedPoint2.Zero;

            if (salt + saline < MinimumSalt)
                continue;

            if (salt > FixedPoint2.Zero && !TerminatingOrDeleted(solutionEntity.Value.Owner))
                changed |= _solutions.RemoveReagent(solutionEntity.Value, Salt.Id, salt) > FixedPoint2.Zero;

            if (saline > FixedPoint2.Zero && !TerminatingOrDeleted(solutionEntity.Value.Owner))
                changed |= _solutions.RemoveReagent(solutionEntity.Value, Saline.Id, saline) > FixedPoint2.Zero;
        }

        return changed;
    }

    private void OnExorcism(ref ExorcismPerformedEvent args)
    {
        // The global event precedes the existing Bible system setting the action cooldown.
        // Ignore repeated UI messages while that action is cooling down.
        if (args.Component.ExorcismActionEntity is not { } action ||
            !TryComp<ActionComponent>(action, out var actionComp) ||
            actionComp.Cooldown?.End > _timing.CurTime)
            return;

        if (TerminatingOrDeleted(args.Performer))
            return;

        var radius = Math.Min(MaxExorcismRadius, args.Component.Range);
        if (radius <= 0)
            return;

        var coords = Transform(args.Performer).Coordinates;
        foreach (var spirit in _lookup.GetEntitiesInRange<RevenantCounterplayComponent>(coords, radius))
        {
            if (spirit.Comp.Residue != null || TerminatingOrDeleted(spirit) ||
                !_interaction.InRangeUnobstructed(args.Performer, spirit.Owner, radius))
                continue;

            Suppress(spirit, ExorcismSuppression);
        }

        foreach (var residue in _lookup.GetEntitiesInRange<RevenantResidueComponent>(coords, radius))
        {
            if (residue.Comp.Spirit != null && !TerminatingOrDeleted(residue) &&
                _interaction.InRangeUnobstructed(args.Performer, residue.Owner, radius))
                QueueDel(residue);
        }
    }

    private bool Suppress(Entity<RevenantCounterplayComponent> spirit, TimeSpan duration)
    {
        var until = _timing.CurTime + duration;
        if (until <= spirit.Comp.SuppressedUntil)
            return false;

        if (spirit.Comp.SuppressedUntil <= _timing.CurTime)
            _popup.PopupEntity(Loc.GetString("ss220-revenant-suppressed"), spirit, spirit);

        spirit.Comp.SuppressedUntil = until;
        RefreshPassiveAura(spirit.Owner, spirit.Comp);

        // Do not make a phasing spirit solid inside a wall; its abilities are still suppressed.
        if (_physics.GetEntitiesIntersectingBody(spirit, (int) CollisionGroup.Impassable).Count == 0)
        {
            // refresh=true retains a longer pre-existing manifestation rather than shortening it.
            _status.TryAddStatusEffect<CorporealComponent>(spirit, Corporeal, duration, true);
        }

        return true;
    }

    /// <summary>
    /// Consume the one allowed reformation. Return false to let normal revenant death proceed.
    /// </summary>
    public bool TryEnterDormancy(Entity<RevenantComponent> spirit)
    {
        if (TerminatingOrDeleted(spirit))
            return false;

        var state = EnsureComp<RevenantCounterplayComponent>(spirit);
        if (state.Residue != null)
            return true;

        if (state.ReformationSpent || IsSuppressed(spirit) ||
            _containers.TryGetContainingContainer(spirit.Owner, out _))
            return false;

        var residue = Spawn(ResiduePrototype, Transform(spirit).Coordinates);
        if (!TryComp<RevenantResidueComponent>(residue, out var residueComp))
        {
            QueueDel(residue);
            return false;
        }

        var container = _containers.EnsureContainer<Container>(residue, DormantContainer);
        if (!_containers.Insert(spirit.Owner, container))
        {
            QueueDel(residue);
            return false;
        }

        state.ReformationSpent = true;
        state.Residue = residue;
        residueComp.Spirit = spirit;
        residueComp.ReformAt = _timing.CurTime + RecoveryDuration;

        // Drop the manifested state (including the hallucination source) whilst hidden in the residue.
        _status.TryRemoveStatusEffect(spirit, Corporeal);
        _stun.TryUpdateStunDuration(spirit, RecoveryDuration);
        _popup.PopupEntity(Loc.GetString("ss220-revenant-dormant"), spirit, spirit);
        return true;
    }

    private void OnResidueInsertAttempt(EntityUid uid, RevenantResidueComponent component, ContainerGettingInsertedAttemptEvent args)
    {
        // Keep the spirit and its shell on the map rather than permitting hidden recovery inside backpacks.
        args.Cancel();
    }

    private void OnResidueShutdown(Entity<RevenantResidueComponent> residue, ref ComponentShutdown args)
    {
        if (residue.Comp.Spirit is not { } uid || TerminatingOrDeleted(uid) ||
            !TryComp<RevenantCounterplayComponent>(uid, out var state) || state.Residue != residue.Owner)
            return;

        // No recovery if the physical shell is destroyed, fully scooped, or removed in round cleanup.
        QueueDel(uid);
    }

    private void Reform(Entity<RevenantResidueComponent> residue)
    {
        if (residue.Comp.Spirit is not { } uid || TerminatingOrDeleted(uid) ||
            !TryComp<RevenantComponent>(uid, out var revenant) ||
            !TryComp<RevenantCounterplayComponent>(uid, out var state) ||
            state.Residue != residue.Owner ||
            !_containers.TryGetContainingContainer(uid, out var container) || container.Owner != residue.Owner)
        {
            QueueDel(residue);
            return;
        }

        // Reformation and the periodic ward pulse have independent deadlines.
        if (HasWard(residue.Owner, holyOnly: true))
        {
            QueueDel(residue);
            return;
        }

        if (!_containers.Remove(uid, container, force: true))
            return;

        // Clear both references before healing or deleting the shell so the deletion handler cannot kill the revived spirit.
        residue.Comp.Spirit = null;
        state.Residue = null;
        state.SuppressedUntil = TimeSpan.Zero;
        _revenant.ChangeEssenceAmount(uid, 35 - revenant.Essence, revenant);
        _popup.PopupEntity(Loc.GetString("ss220-revenant-reformed"), uid, uid);
        QueueDel(residue);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var spirits = EntityQueryEnumerator<RevenantComponent, RevenantCounterplayComponent>();
        while (spirits.MoveNext(out var uid, out _, out var state))
        {
            if (state.Residue != null || now < state.CheckWardAfter)
                continue;

            state.CheckWardAfter = now + WardInterval;
            if (HasWard(uid) && Suppress((uid, state), WardSuppression))
                continue;

            RefreshPassiveAura(uid, state);
        }

        var residues = EntityQueryEnumerator<RevenantResidueComponent>();
        while (residues.MoveNext(out var uid, out var residue))
        {
            if (residue.Spirit == null || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (now >= residue.CheckWardAfter)
            {
                residue.CheckWardAfter = now + WardInterval;
                if (HasWard(uid, holyOnly: true))
                {
                    QueueDel(uid);
                    continue;
                }
            }

            if (now >= residue.ReformAt)
                Reform((uid, residue));
        }
    }
}
