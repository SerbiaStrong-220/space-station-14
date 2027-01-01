// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Magic.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Content.Shared.Speech.Muting;
using Content.Shared.SSDIndicator;

namespace Content.Shared.SS220.Actions;

public sealed partial class ActionRequirementsSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActionRequirementsComponent, ActionValidateEvent>(OnValidate);
        SubscribeLocalEvent<ActionRequirementsComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ActionComponent, ExaminedEvent>(OnActionExamined);
    }

    /// <summary>
    /// Checks performer requirements without changing action or performer state.
    /// Server-only callers send feedback directly to the performer instead of predicting it.
    /// </summary>
    public bool CanUse(Entity<ActionRequirementsComponent?> ent, EntityUid performer, bool serverOnly = false)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, logMissing: false))
            return true;

        if (ent.Comp.RequiresWizardClothes && !HasWizardClothes(performer))
            return Reject(performer, Loc.GetString("spell-requirements-failed"), serverOnly);

        if (ent.Comp.RequiresSpeech &&
            (!TryComp<SpeechComponent>(performer, out var speech) || !speech.Enabled || HasComp<MutedComponent>(performer)))
        {
            return Reject(performer, Loc.GetString("ss220-action-requires-speech"), serverOnly);
        }

        if (ent.Comp.RequiredFreeHands > 0 &&
            (!TryComp<HandsComponent>(performer, out var hands) || _hands.CountFreeHands((performer, hands)) < ent.Comp.RequiredFreeHands))
        {
            return Reject(performer, Loc.GetString("ss220-action-requires-free-hands", ("count", ent.Comp.RequiredFreeHands)), serverOnly);
        }

        if (ent.Comp.BlockedWhenPacified && HasComp<PacifiedComponent>(performer))
            return Reject(performer, Loc.GetString("ss220-action-blocked-when-pacified"), serverOnly);

        if (!float.IsFinite(ent.Comp.StaminaCost) || ent.Comp.StaminaCost < 0 ||
            (ent.Comp.StaminaCost > 0 && !_stamina.CanSpendStamina(performer, ent.Comp.StaminaCost)))
        {
            return Reject(performer, Loc.GetString("ss220-action-not-enough-stamina"), serverOnly);
        }

        return true;
    }

    private bool HasWizardClothes(EntityUid performer)
    {
        return HasWizardClothesInSlot(performer, SlotFlags.HEAD) && HasWizardClothesInSlot(performer, SlotFlags.OUTERCLOTHING);
    }

    private bool HasWizardClothesInSlot(EntityUid performer, SlotFlags flags)
    {
        var slots = _inventory.GetSlotEnumerator(performer, flags);
        var found = false;
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } item || !HasComp<WizardClothesComponent>(item))
                return false;

            found = true;
        }

        return found;
    }

    /// <summary>
    /// Checks target requirements without changing state. An entity target is mandatory when any
    /// target requirement is configured.
    /// </summary>
    public bool CanTarget(Entity<ActionRequirementsComponent?> ent, EntityUid performer, EntityUid? target, bool serverOnly = false, bool showFeedback = true)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, logMissing: false) ||
            (!ent.Comp.BlocksSsdTargets && ent.Comp.AllowedTargetStates.Count == 0))
        {
            return true;
        }

        if (target is not { } targetUid || TerminatingOrDeleted(targetUid))
            return Reject(performer, Loc.GetString("ss220-action-target-invalid-state"), serverOnly, showFeedback);

        if (ent.Comp.BlocksSsdTargets && TryComp<SSDIndicatorComponent>(targetUid, out var ssd) && ssd.IsSSD)
            return Reject(performer, Loc.GetString("ss220-action-target-ssd"), serverOnly, showFeedback);

        if (ent.Comp.AllowedTargetStates.Count > 0 &&
            !(ent.Comp.AllowedTargetStates.Contains(MobState.Alive) && _mobState.IsAlive(targetUid)) &&
            !(ent.Comp.AllowedTargetStates.Contains(MobState.Critical) && _mobState.IsCritical(targetUid)) &&
            !(ent.Comp.AllowedTargetStates.Contains(MobState.Dead) && _mobState.IsDead(targetUid)))
        {
            return Reject(performer, Loc.GetString("ss220-action-target-invalid-state"), serverOnly, showFeedback);
        }

        return true;
    }

    private void OnValidate(Entity<ActionRequirementsComponent> ent, ref ActionValidateEvent args)
    {
        if (args.Invalid)
            return;

        TryGetEntity(args.Input.EntityTarget, out var target);
        args.Invalid = !CanUse(ent.AsNullable(), args.User, args.ServerOnly) ||
            !CanTarget(ent.AsNullable(), args.User, target, args.ServerOnly);
    }

    /// <summary>
    /// Commits the cost captured before an action handler executes. Called only on success,
    /// even if the action entity itself has been removed by that handler.
    /// </summary>
    public void CompleteCost(EntityUid performer, float staminaCost)
    {
        if (staminaCost > 0 && !TerminatingOrDeleted(performer))
        {
            _stamina.SpendAcceptedStamina(performer, staminaCost);
        }
    }

    private void OnActionExamined(Entity<ActionComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.UseDelay is { } delay && delay > TimeSpan.Zero)
            args.PushMarkup(Loc.GetString("ss220-action-cooldown", ("seconds", delay.TotalSeconds)));
    }

    private void OnExamined(Entity<ActionRequirementsComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.RequiredFreeHands > 0)
            args.PushMarkup(Loc.GetString("ss220-action-free-hands-examine", ("count", ent.Comp.RequiredFreeHands)));

        if (ent.Comp.RequiresWizardClothes)
            args.PushMarkup(Loc.GetString("ss220-action-wizard-clothes-examine"));

        if (ent.Comp.StaminaCost > 0)
            args.PushMarkup(Loc.GetString("ss220-action-stamina-cost-examine", ("cost", ent.Comp.StaminaCost)));
    }

    private bool Reject(EntityUid performer, string message, bool serverOnly, bool showFeedback = true)
    {
        if (!showFeedback)
            return false;

        if (serverOnly)
            _popup.PopupEntity(message, performer, performer);
        else
            _popup.PopupClient(message, performer, performer);

        return false;
    }
}
