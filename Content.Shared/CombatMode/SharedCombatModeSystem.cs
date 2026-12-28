using Content.Shared.Actions;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared.CombatMode;

public abstract class SharedCombatModeSystem : EntitySystem
{
    [Dependency] protected readonly IGameTiming Timing = default!;
    [Dependency] private   readonly SharedActionsSystem _actionsSystem = default!;
    [Dependency] private   readonly SharedPopupSystem _popup = default!;
    [Dependency] private   readonly SharedMindSystem  _mind = default!;
    [Dependency] private   readonly SharedMouseRotatorSystem _mouseRotator = default!; // SS220-Grabs
    [Dependency] private   readonly SharedNPCSystem _npc = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CombatModeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<CombatModeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CombatModeComponent, ToggleCombatActionEvent>(OnActionPerform);
    }

    private void OnMapInit(EntityUid uid, CombatModeComponent component, MapInitEvent args)
    {
        _actionsSystem.AddAction(uid, ref component.CombatToggleActionEntity, component.CombatToggleAction);
        Dirty(uid, component);
    }

    private void OnShutdown(EntityUid uid, CombatModeComponent component, ComponentShutdown args)
    {
        _actionsSystem.RemoveAction(uid, component.CombatToggleActionEntity);

        _mouseRotator.SetEnabled(uid, false); // SS220-Grabs
    }

    protected void OnActionPerform(EntityUid uid, CombatModeComponent component, ToggleCombatActionEvent args)//SS220 weapon overhaul
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SetInCombatMode(uid, !component.IsInCombatMode, component);

        var msg = component.IsInCombatMode ? "action-popup-combat-enabled" : "action-popup-combat-disabled";
        _popup.PopupClient(Loc.GetString(msg), args.Performer, args.Performer);
    }

    public void SetCanDisarm(EntityUid entity, bool? canDisarm, CombatModeComponent? component = null) //SS220-zombie-infection-diagnosis
    {
        if (!Resolve(entity, ref component))
            return;

        component.CanDisarm = canDisarm;
    }

    //SS220-zombie-infection-diagnosis begin
    /// <summary>
    /// Whether disarming is enabled, disabled, or unsupported by this entity.
    /// </summary>
    public bool? GetCanDisarm(EntityUid entity)
    {
        return TryComp<CombatModeComponent>(entity, out var component) ? component.CanDisarm : null;
    }
    //SS220-zombie-infection-diagnosis end

    public bool IsInCombatMode(EntityUid? entity, CombatModeComponent? component = null)
    {
        return entity != null && Resolve(entity.Value, ref component, false) && component.IsInCombatMode;
    }

    public virtual void SetInCombatMode(EntityUid entity, bool value, CombatModeComponent? component = null)
    {
        if (!Resolve(entity, ref component))
            return;

        if (component.IsInCombatMode == value)
            return;

        component.IsInCombatMode = value;
        Dirty(entity, component);

        if (component.CombatToggleActionEntity != null)
            _actionsSystem.SetToggled(component.CombatToggleActionEntity, component.IsInCombatMode);

        // SS220 combat mode logic extension begin
        if (component.IsInCombatMode)
        {
            var onEv = new CombatModeEnabledEvent();
            RaiseLocalEvent(entity, ref onEv);
        }
        else
        {
            var offEv = new CombatModeDisabledEvent();
            RaiseLocalEvent(entity, ref offEv);
        }
        // SS220 combat mode logic extension end

        // Change mouse rotator comps if flag is set
        if (!component.ToggleMouseRotator || _npc.IsNpc(entity) && !_mind.TryGetMind(entity, out _, out _))
            return;

        _mouseRotator.SetEnabled(entity, value); // SS220-Grabs
    }

    // SS220-grabs-move-rotator-to-system-begin
    // private void SetMouseRotatorComponents(EntityUid uid, bool value)
    // {
    //     if (value)
    //     {
    //         EnsureComp<MouseRotatorComponent>(uid);
    //         EnsureComp<NoRotateOnMoveComponent>(uid);
    //     }
    //     else
    //     {
    //         RemComp<MouseRotatorComponent>(uid);
    //         RemComp<NoRotateOnMoveComponent>(uid);
    //     }
    // }
    // SS220-grabs-move-rotator-to-system-end
}

public sealed partial class ToggleCombatActionEvent : InstantActionEvent
{

}

// SS220 combat mode logic extension begin
[ByRefEvent]
public record struct CombatModeEnabledEvent : IInventoryRelayEvent
{
    public SlotFlags TargetSlots { get; set; }
}

[ByRefEvent]
public record struct CombatModeDisabledEvent : IInventoryRelayEvent
{
    public SlotFlags TargetSlots { get; set; }
}
// SS220 combat mode logic extension end
