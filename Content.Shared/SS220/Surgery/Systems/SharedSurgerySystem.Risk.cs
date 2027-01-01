// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.SS220.Surgery.Components;
using Content.Shared.SS220.Surgery.Graph;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Surgery.Systems;

public abstract partial class SharedSurgerySystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    /// Analgesia of the medicine, counts only for surgery and, unlike pain numbness, keeps the health shown.
    /// </summary>
    private static readonly EntProtoId SurgicalAnalgesia = "StatusEffectSurgicalAnalgesia";

    private void InitializeRisk()
    {
        SubscribeLocalEvent<SurgeryToolComponent, GetSurgeryDelayModifiersEvent>(OnToolGetDelayModifiers);
        SubscribeLocalEvent<SurgeryToolComponent, GetSurgeryFailureChanceEvent>(OnToolGetFailureChance);
        SubscribeLocalEvent<OperatingTableComponent, GetSurgeryDelayModifiersEvent>(OnTableGetDelayModifiers);
        SubscribeLocalEvent<OperatingTableComponent, GetSurgeryFailureChanceEvent>(OnTableGetFailureChance);
    }

    private void OnToolGetDelayModifiers(Entity<SurgeryToolComponent> entity, ref GetSurgeryDelayModifiersEvent args)
    {
        args.Multiplier *= entity.Comp.SpeedModifier;
    }

    private void OnToolGetFailureChance(Entity<SurgeryToolComponent> entity, ref GetSurgeryFailureChanceEvent args)
    {
        args.FlatModifier += entity.Comp.FailureModifier;
    }

    private void OnTableGetDelayModifiers(Entity<OperatingTableComponent> entity, ref GetSurgeryDelayModifiersEvent args)
    {
        args.Multiplier *= entity.Comp.SpeedModifier;
    }

    private void OnTableGetFailureChance(Entity<OperatingTableComponent> entity, ref GetSurgeryFailureChanceEvent args)
    {
        args.FlatModifier += entity.Comp.FailureModifier;
    }

    /// <summary>
    /// Checks whether the patient is anesthetized (sleeping, pain-numb from analgesics, or unconscious/dead).
    /// </summary>
    public bool IsPatientAnesthetized(EntityUid patient)
    {
        if (!TryComp<MobStateComponent>(patient, out var mobState) || _mobState.IsIncapacitated(patient, mobState))
            return true;

        if (HasComp<SleepingComponent>(patient))
            return true;

        if (_statusEffects.HasEffectComp<PainNumbnessStatusEffectComponent>(patient) || _statusEffects.HasStatusEffect(patient, SurgicalAnalgesia))
            return true;

        return false;
    }

    /// <summary>
    /// Checks whether the patient is buckled onto an <see cref="OperatingTableComponent"/>.
    /// </summary>
    public bool TryGetOperatingTable(EntityUid patient, out Entity<OperatingTableComponent> table)
    {
        table = default;

        if (!TryComp<BuckleComponent>(patient, out var buckle) ||
            !buckle.Buckled ||
            buckle.BuckledTo is not { } strapUid ||
            !TryComp<OperatingTableComponent>(strapUid, out var tableComp))
        {
            return false;
        }

        table = (strapUid, tableComp);
        return true;
    }

    /// <summary>
    /// Calculates the modified delay of a surgery edge taking into account surgeon skills, tool, and table.
    /// </summary>
    public float GetStepDelay(Entity<SurgeryPatientComponent?> patient, EntityUid surgeon, EntityUid? tool, SurgeryGraphEdge edge)
    {
        var baseDelay = SurgeryGraph.Delay(edge) ?? ErrorGettingDelayDelay;
        if (!Resolve(patient, ref patient.Comp))
            return baseDelay;

        var skillEv = new GetSurgeryDelayModifiersEvent(0f, 1f);

        RaiseLocalEvent(surgeon, ref skillEv);

        var skillMultiplier = edge.DeceaseSkillBonus && skillEv.Multiplier < 1f
            ? (skillEv.Multiplier - 1f) / 2f + 1f
            : skillEv.Multiplier;

        var envEv = new GetSurgeryDelayModifiersEvent(0f, 1f);

        if (tool is { } toolUid)
            RaiseLocalEvent(toolUid, ref envEv);

        if (TryGetOperatingTable(patient, out var table))
            RaiseLocalEvent(table, ref envEv);
        else
            envEv.Multiplier *= _buckle.IsBuckled(patient) ? patient.Comp.NoOperatingTableDelayMultiplier : patient.Comp.FloorDelayMultiplier;

        if (IsImprovisedForEdge(tool, edge))
            envEv.Multiplier *= patient.Comp.ImprovisedToolDelayMultiplier;

        var totalDelay = baseDelay * skillMultiplier * envEv.Multiplier + skillEv.FlatModifier + envEv.FlatModifier;
        return MathF.Max(patient.Comp.MinStepDelay, totalDelay);
    }

    /// <summary>
    /// Calculates the final probability [0..<see cref="SurgeryPatientComponent.MaxStepFailureChance"/>] of failing a surgery step.
    /// </summary>
    public float GetStepFailureChance(Entity<SurgeryPatientComponent?> patient, EntityUid surgeon, EntityUid? tool, SurgeryGraphEdge edge)
    {
        var baseChance = SurgeryGraph.FailureChance(edge) ?? 0f;
        if (!Resolve(patient, ref patient.Comp))
            return baseChance;

        var failEv = new GetSurgeryFailureChanceEvent(baseChance, 1f);

        RaiseLocalEvent(surgeon, ref failEv);

        if (tool is { } toolUid)
            RaiseLocalEvent(toolUid, ref failEv);

        if (TryGetOperatingTable(patient, out var table))
            RaiseLocalEvent(table, ref failEv);
        else
            failEv.FlatModifier += _buckle.IsBuckled(patient) ? patient.Comp.NoOperatingTableFailurePenalty : patient.Comp.FloorFailurePenalty;

        if (IsImprovisedForEdge(tool, edge))
            failEv.FlatModifier += patient.Comp.ImprovisedToolFailurePenalty;

        if (!IsPatientAnesthetized(patient) && !IsPainlessTool(tool) && !SurgeryGraph.IsPainless(edge))
            failEv.FlatModifier += patient.Comp.UnanesthetizedFailurePenalty;

        var total = failEv.FlatModifier * failEv.Multiplier;
        return Math.Clamp(total, 0f, patient.Comp.MaxStepFailureChance);
    }

    /// <summary>
    /// Returns true when the tool being used does not cause patient pain or pain-related failure penalties.
    /// </summary>
    public bool IsPainlessTool(EntityUid? tool)
    {
        if (tool is not { } toolUid)
            return false;

        if (TryComp<SurgeryToolComponent>(toolUid, out var surgeryTool) && surgeryTool.IsPainless)
            return true;

        return HasComp<ImplantCheckInSurgeryComponent>(toolUid);
    }

    protected virtual void OnPatientPain(EntityUid patient)
    {
    }
}
