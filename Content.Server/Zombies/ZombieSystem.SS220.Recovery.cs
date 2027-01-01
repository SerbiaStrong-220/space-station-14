// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.SS220.Zombies.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.SS220.Surgery.Components;
using Content.Shared.SS220.Zombies.Events;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    [Dependency] private SharedDoAfterSystem _recoveryDoAfter = default!;
    [Dependency] private SharedInteractionSystem _recoveryInteraction = default!;
    [Dependency] private ActionBlockerSystem _recoveryBlocker = default!;
    [Dependency] private SharedSolutionContainerSystem _recoverySolutions = default!;
    [Dependency] private HealthAnalyzerSystem _recoveryAnalyzer = default!;
    [Dependency] private InjectorSystem _recoveryInjector = default!;
    [Dependency] private IAdminLogManager _recoveryLogger = default!;

    private static readonly ProtoId<TagPrototype> RecoveryBedTag = "Bed";
    // SS220 uses the existing global DoAfter delay modifier (0.75 by default): 30s nominal results in 22.5s.
    private static readonly TimeSpan RecoveryDuration = TimeSpan.FromSeconds(30);
    private static readonly FixedPoint2 RecoveryDose = FixedPoint2.New(10);
    private static readonly ReagentId RecoveryReagent = new("Ambuzol", null);
    private static readonly TimeSpan MaterialCheckInterval = TimeSpan.FromSeconds(0.5);

    private void InitializeRecovery()
    {
        SubscribeLocalEvent<ZombieComponent, ComponentShutdown>(OnRecoveryZombieShutdown);
        SubscribeLocalEvent<ZombieRecoveryComponent, ComponentShutdown>(OnRecoveryShutdown);
        SubscribeLocalEvent<ZombieRecoveryComponent, GetVerbsEvent<Verb>>(OnRecoveryVerb);
        SubscribeLocalEvent<ZombieRecoveryComponent, ZombieRecoveryDoAfterEvent>(OnRecoveryComplete);
        SubscribeLocalEvent<ZombieRecoveryComponent, DoAfterAttemptEvent<ZombieRecoveryDoAfterEvent>>(OnRecoveryAttempt);
        InitializeRecoveryState();
    }

    /// <summary>
    /// True only when the original mind still owns the same living transformed body.
    /// Visiting a ghost or disconnecting does not transfer ownership.
    /// </summary>
    public bool CanRecoverZombie(EntityUid patient)
    {
        return TryComp<ZombieRecoveryComponent>(patient, out var recovery) && CanRecoverZombie((patient, recovery));
    }

    private bool CanRecoverZombie(Entity<ZombieRecoveryComponent> patient)
    {
        if (!IsRecoveryEntityAvailable(patient))
            return false;

        if (!HasComp<ZombieComponent>(patient) || !IsTreatableInfection(patient) || HasComp<GhostRoleComponent>(patient))
            return false;

        if (!TryComp<MobStateComponent>(patient, out var state) || state.CurrentState is not (MobState.Alive or MobState.Critical))
            return false;

        return _mind.TryGetMind(patient, out var mindId, out var mind) &&
               mindId == patient.Comp.OriginalMind && mind.OwnedEntity == patient.Owner;
    }

    private bool IsRecoveryEntityAvailable(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    }

    private bool IsTreatableInfection(EntityUid patient)
    {
        return !HasComp<IncurableZombieComponent>(patient) && !HasComp<InitialInfectedComponent>(patient);
    }

    private bool IsTreatmentBusy(ZombieRecoveryComponent recovery)
    {
        if (recovery.ActiveTreatment is null)
            return false;

        // The native DoAfter can disappear with a deleted operator. Release that reservation on the next interaction.
        if (recovery.TreatmentId is null || IsActiveRecoveryDoAfter(recovery))
            return true;

        ClearTreatment(recovery);
        return false;
    }

    private bool IsActiveRecoveryDoAfter(ZombieRecoveryComponent recovery)
    {
        return recovery.TreatmentId is { } id && recovery.ActiveTreatment is { } treatment &&
               _recoveryDoAfter.IsRunningEvent(id, treatment);
    }

    private void OnRecoveryZombieShutdown(Entity<ZombieComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<ZombieRecoveryComponent>(ent);
    }

    private void OnRecoveryShutdown(Entity<ZombieRecoveryComponent> ent, ref ComponentShutdown args)
    {
        var treatmentId = IsActiveRecoveryDoAfter(ent.Comp) ? ent.Comp.TreatmentId : null;
        ClearTreatment(ent.Comp);
        if (treatmentId != null)
            _recoveryDoAfter.Cancel(treatmentId);
    }

    private static void ClearTreatment(ZombieRecoveryComponent recovery)
    {
        recovery.ActiveTreatment = null;
        recovery.TreatmentId = null;
        recovery.TreatingUser = null;
        recovery.TreatmentSolution = null;
    }

    private void OnRecoveryVerb(Entity<ZombieRecoveryComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.User == ent.Owner || !CanRecoverZombie(ent) || IsTreatmentBusy(ent.Comp))
            return;

        if (!_hands.TryGetActiveItem(args.User, out var analyzer) || !HasComp<HealthAnalyzerComponent>(analyzer))
            return;

        var user = args.User;
        var patient = ent.Owner;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("zombie-recovery-verb"),
            Act = () => StartRecovery(patient, user, analyzer.Value),
        });
    }

    private void StartRecovery(EntityUid patient, EntityUid user, EntityUid analyzer)
    {
        if (!TryComp<ZombieRecoveryComponent>(patient, out var recovery) ||
            !CanRecoverZombie((patient, recovery)) || IsTreatmentBusy(recovery))
            return;

        if (!IsRecoveryEntityAvailable(user) || !IsRecoveryEntityAvailable(analyzer))
            return;

        if (!_hands.TryGetActiveItem(user, out var heldAnalyzer) || heldAnalyzer != analyzer)
            return;

        if (!IsOnRecoveryBed(patient))
        {
            _popup.PopupEntity(Loc.GetString("zombie-recovery-bed-required"), patient, user);
            return;
        }

        if (!IsTorsoAccessible(patient))
        {
            _popup.PopupEntity(Loc.GetString("zombie-recovery-torso-required"), patient, user);
            return;
        }

        if (!_recoveryAnalyzer.IsScanningPatient(analyzer, patient))
        {
            _popup.PopupEntity(Loc.GetString("zombie-recovery-scan-required"), patient, user);
            return;
        }

        var injector = _hands.EnumerateHeld(user).FirstOrDefault(item => item != analyzer && HasRecoveryDose(item, out _));
        if (!injector.IsValid())
        {
            _popup.PopupEntity(Loc.GetString("zombie-recovery-dose-required"), patient, user);
            return;
        }

        if (!ValidateRecovery((patient, recovery), user, analyzer, injector, out var dose) || dose is null)
            return;

        var treatment = new ZombieRecoveryDoAfterEvent(GetNetEntity(injector));
        recovery.ActiveTreatment = treatment;
        recovery.TreatingUser = user;
        recovery.TreatmentSolution = dose.Value.Owner;
        recovery.NextMaterialCheck = _timing.CurTime + MaterialCheckInterval;
        if (_recoveryDoAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, RecoveryDuration,
            treatment, patient, target: patient, used: analyzer)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            AttemptFrequency = AttemptFrequency.EveryTick,
            CancelDuplicate = false,
        }, out var treatmentId))
        {
            // Admin instant-DoAfter may have already finished and cleared the reservation.
            if (ReferenceEquals(recovery.ActiveTreatment, treatment))
            {
                recovery.TreatmentId = treatmentId;
                _popup.PopupEntity(Loc.GetString("zombie-recovery-started"), patient, user);
            }
        }
        else
        {
            ClearTreatment(recovery);
        }
    }

    private bool IsOnRecoveryBed(EntityUid patient)
    {
        return HasComp<SurgeryPatientComponent>(patient) &&
               TryComp<BuckleComponent>(patient, out var buckle) && buckle.BuckledTo is { } bed && IsRecoveryEntityAvailable(bed) &&
               (_tag.HasTag(bed, RecoveryBedTag) || HasComp<StasisBedComponent>(bed));
    }

    private bool IsTorsoAccessible(EntityUid patient)
    {
        return !_inventory.TryGetSlotEntity(patient, "jumpsuit", out _) &&
               !_inventory.TryGetSlotEntity(patient, "outerClothing", out _);
    }

    private bool HasRecoveryDose(EntityUid injector, out Entity<SolutionComponent>? solution)
    {
        solution = null;
        return IsRecoveryEntityAvailable(injector) &&
               _recoveryInjector.TryGetInjectorSolution(injector, out solution) &&
               solution is { } reagentSolution && IsRecoveryEntityAvailable(reagentSolution.Owner) &&
               ContainsRecoveryDose(reagentSolution.Comp.Solution);
    }

    private static bool ContainsRecoveryDose(Solution solution)
    {
        // Plain Ambuzol uses empty reagent data. Avoid ReagentId.Equals/LINQ allocations on each treatment tick.
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Reagent.Prototype == RecoveryReagent.Prototype && reagent.Reagent.Data is { Count: 0 })
                return reagent.Quantity >= RecoveryDose;
        }

        return false;
    }

    /// <summary>
    /// Cheap checks for conditions not already covered by the native DoAfter movement, distance and interaction validation.
    /// </summary>
    private bool ValidateRecoveryState(Entity<ZombieRecoveryComponent> patient, EntityUid user, EntityUid analyzer, EntityUid injector)
    {
        if (user == patient.Owner || injector == analyzer || !CanRecoverZombie(patient))
            return false;

        if (!IsOnRecoveryBed(patient) || !IsTorsoAccessible(patient))
            return false;

        if (!IsRecoveryEntityAvailable(user) || !IsRecoveryEntityAvailable(analyzer) || !IsRecoveryEntityAvailable(injector))
            return false;

        if (!HasComp<ActorComponent>(user) || !_mobState.IsAlive(user))
            return false;

        if (!_hands.TryGetActiveItem(user, out var active) || active != analyzer || !_hands.IsHolding(user, injector))
            return false;

        return _recoveryAnalyzer.IsScanningPatient(analyzer, patient);
    }

    private bool ValidateRecoveryMaterials(EntityUid user, EntityUid analyzer, EntityUid injector, out Entity<SolutionComponent>? dose)
    {
        dose = null;
        if (!_recoveryBlocker.CanUseHeldEntity(user, analyzer) || !_recoveryBlocker.CanUseHeldEntity(user, injector))
            return false;

        return HasRecoveryDose(injector, out dose);
    }

    private bool ValidateRecovery(Entity<ZombieRecoveryComponent> patient, EntityUid user, EntityUid analyzer, EntityUid injector,
        out Entity<SolutionComponent>? dose)
    {
        dose = null;
        return ValidateRecoveryState(patient, user, analyzer, injector) &&
               _recoveryInteraction.InRangeAndAccessible(user, patient.Owner) && _recoveryBlocker.CanInteract(user, patient) &&
               ValidateRecoveryMaterials(user, analyzer, injector, out dose);
    }

    private void OnRecoveryAttempt(EntityUid uid, ZombieRecoveryComponent component, DoAfterAttemptEvent<ZombieRecoveryDoAfterEvent> args)
    {
        var ev = args.Event;
        if (!ReferenceEquals(component.ActiveTreatment, ev) || component.TreatingUser != ev.User || ev.Target != uid ||
            ev.Used is not { } analyzer || !TryResolveRecoveryInjector(ev, out var injector) ||
            !ValidateRecoveryState((uid, component), ev.User, analyzer, injector))
        {
            args.Cancel();
            return;
        }

        // Read the original solution directly on every tick so losing medicine immediately cancels the procedure.
        // Re-resolving injector containers and their interaction events is only necessary twice a second and at completion.
        if (component.TreatmentSolution is not { } solutionUid || !IsRecoveryEntityAvailable(solutionUid) ||
            !TryComp<SolutionComponent>(solutionUid, out var solution) || !ContainsRecoveryDose(solution.Solution))
        {
            args.Cancel();
            return;
        }

        if (_timing.CurTime < component.NextMaterialCheck)
            return;

        component.NextMaterialCheck = _timing.CurTime + MaterialCheckInterval;
        if (!ValidateRecoveryMaterials(ev.User, analyzer, injector, out var dose) || dose?.Owner != component.TreatmentSolution)
            args.Cancel();
    }

    private bool TryResolveRecoveryInjector(ZombieRecoveryDoAfterEvent ev, out EntityUid injector)
    {
        if (!TryGetEntity(ev.Injector, out var entity))
        {
            injector = EntityUid.Invalid;
            return false;
        }

        injector = entity.Value;
        return IsRecoveryEntityAvailable(injector);
    }

    private void OnRecoveryComplete(Entity<ZombieRecoveryComponent> ent, ref ZombieRecoveryDoAfterEvent args)
    {
        if (!ReferenceEquals(ent.Comp.ActiveTreatment, args) || ent.Comp.TreatingUser != args.User)
            return;

        var originalSolution = ent.Comp.TreatmentSolution;
        ClearTreatment(ent.Comp);
        if (args.Handled || args.Cancelled || args.Target != ent.Owner || args.Used is not { } analyzer ||
            !TryResolveRecoveryInjector(args, out var injector) ||
            !ValidateRecovery(ent, args.User, analyzer, injector, out var dose) || dose is null || dose.Value.Owner != originalSolution)
            return;

        if (!IsRecoveryEntityAvailable(dose.Value.Owner) || !CanRecoverZombie(ent))
            return;

        args.Handled = true;
        if (_recoverySolutions.RemoveReagent(dose.Value, RecoveryReagent, RecoveryDose) != RecoveryDose)
            return;

        // Removing reagent can raise local events; never restore a disappearing or replaced patient.
        if (!TryComp<ZombieRecoveryComponent>(ent.Owner, out var current) ||
            !ReferenceEquals(current, ent.Comp) || !CanRecoverZombie(ent))
        {
            return;
        }

        RecoverZombie(ent, ent.Comp);
        if (!IsRecoveryEntityAvailable(ent.Owner) || HasComp<ZombieComponent>(ent))
            return;

        if (!_mind.TryGetMind(ent.Owner, out var mindId, out var mind) ||
            mindId != ent.Comp.OriginalMind || mind.OwnedEntity != ent.Owner)
        {
            return;
        }

        // Restore only abilities owned by current body components, not removed game-rule roles.
        var recovered = new ZombieRecoveredEvent();
        RaiseLocalEvent(ent.Owner, ref recovered);

        _recoveryLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(args.User):player} cured {ToPrettyString(ent.Owner):target} of zombification using {RecoveryDose}u Ambuzol from {ToPrettyString(injector):tool}");
        _popup.PopupEntity(Loc.GetString("zombie-recovery-success"), ent, args.User);
        _popup.PopupEntity(Loc.GetString("zombie-recovery-patient"), ent, ent);
    }
}
