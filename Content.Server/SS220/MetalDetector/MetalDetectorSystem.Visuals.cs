// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.SS220.MetalDetector;
using Content.Shared.Wires;
using Robust.Shared.Localization;
using Robust.Shared.Timing;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Sprites, power supply and the security on/off switch of the gate.
/// </summary>
public sealed partial class MetalDetectorSystem
{
    private void OnUnpaused(Entity<MetalDetectorComponent> ent, ref EntityUnpausedEvent args)
    {
        var comp = ent.Comp;
        comp.PowerLostAt += args.PausedTime;
        if (comp.ReactionEndsAt != TimeSpan.Zero)
            comp.ReactionEndsAt += args.PausedTime;
        if (comp.NextFeedback != TimeSpan.Zero)
            comp.NextFeedback += args.PausedTime;
        if (comp.NextGreeting != TimeSpan.Zero)
            comp.NextGreeting += args.PausedTime;
        if (comp.NextNoAccessPopup != TimeSpan.Zero)
            comp.NextNoAccessPopup += args.PausedTime;
    }

    private void InitializeVisuals()
    {
        SubscribeLocalEvent<MetalDetectorComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<MetalDetectorComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<MetalDetectorComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<MetalDetectorComponent, ExaminedEvent>(OnExamined);
    }

    private void SetVisualState(EntityUid uid, MetalDetectorVisualState state)
    {
        _appearance.SetData(uid, MetalDetectorVisuals.State, state);
    }

    private void OnPowerChanged(Entity<MetalDetectorComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered)
        {
            ent.Comp.PowerLostAt = null;
            UpdateVisualState(ent.Owner);
            ReactToVisitors(ent);

            if (ent.Comp.ReactionEndsAt == TimeSpan.Zero)
                RemComp<MetalDetectorPendingVisualComponent>(ent.Owner);
            return;
        }

        // The amber emergency lights burn for a few seconds after the APC is gone, then the gate goes dark.
        ent.Comp.PowerLostAt = _timing.CurTime;
        EnsureComp<MetalDetectorPendingVisualComponent>(ent.Owner);
        UpdateVisualState(ent.Owner);
    }

    /// <summary>
    /// Security button: switches the gate on and off. The panel must be closed, otherwise the click opens the wires.
    /// </summary>
    private void OnActivate(Entity<MetalDetectorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        if (TryComp<WiresPanelComponent>(ent.Owner, out var panel) && panel.Open)
            return;

        if (!_accessReader.IsAllowed(args.User, ent.Owner))
        {
            // Clicking a locked gate repeatedly should not flood the chat.
            if (_timing.CurTime >= ent.Comp.NextNoAccessPopup)
            {
                ent.Comp.NextNoAccessPopup = _timing.CurTime + ent.Comp.NoAccessPopupCooldown;
                _popup.PopupEntity(Loc.GetString(ent.Comp.NoAccessPopup),
                    ent.Owner,
                    args.User,
                    PopupType.MediumCaution);
            }

            args.Handled = true;
            return;
        }

        ent.Comp.SwitchedOn = !ent.Comp.SwitchedOn;
        _audio.PlayPvs(ent.Comp.SwitchSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString(ent.Comp.SwitchedOn
            ? ent.Comp.SwitchedOnPopup
            : ent.Comp.SwitchedOffPopup), ent.Owner, args.User, PopupType.Medium);

        UpdateVisualState(ent.Owner);

        // Switched back on: everyone still inside gets checked again.
        if (ent.Comp.SwitchedOn)
            ReactToVisitors(ent);

        args.Handled = true;
    }

    /// <summary>
    /// Shows the current state on examine so a dead gate does not look broken.
    /// </summary>
    private void OnExamined(Entity<MetalDetectorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (!ent.Comp.SwitchedOn)
            args.PushMarkup(Loc.GetString(ent.Comp.ExamineOff));
        else if (!_power.IsPowered(ent.Owner))
            args.PushMarkup(Loc.GetString(ent.Comp.ExamineNoPower));
    }

    /// <summary>
    /// Idle sprite depends on the switch and the APC; the alarm and the discharge reset it when they end.
    /// </summary>
    private void UpdateVisualState(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<MetalDetectorComponent>(uid, out var comp))
            return;

        SetVisualState(uid, GetIdleVisual(uid, comp));
    }

    private MetalDetectorVisualState GetIdleVisual(EntityUid uid, MetalDetectorComponent comp)
    {
        if (!comp.SwitchedOn)
            return MetalDetectorVisualState.Off;

        if (!_power.IsPowered(uid))
        {
            // Amber lights hold only for the grace period after the APC is gone.
            var amber = comp.PowerLostAt is { } lost && _timing.CurTime - lost < comp.EmergencyGlowDuration;
            return amber ? MetalDetectorVisualState.NoPower : MetalDetectorVisualState.Off;
        }

        return MetalDetectorVisualState.Normal;
    }

    /// <summary>
    /// Handles the temporary reaction sprite and the amber glow by their deadlines instead of spawning timers.
    /// Only gates marked with <see cref="MetalDetectorPendingVisualComponent"/> are visited.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MetalDetectorPendingVisualComponent, MetalDetectorComponent>();

        while (query.MoveNext(out var uid, out _, out var comp))
        {
            var pending = false;

            if (comp.ReactionEndsAt > TimeSpan.Zero)
            {
                if (now < comp.ReactionEndsAt)
                    pending = true;
                else
                {
                    comp.ReactionEndsAt = TimeSpan.Zero;
                    UpdateVisualState(uid);
                }
            }

            if (comp.PowerLostAt is { } lost)
            {
                if (now - lost < comp.EmergencyGlowDuration)
                    pending = true;
                else
                {
                    comp.PowerLostAt = null;

                    // Do not interrupt a reaction sprite that is still running.
                    if (comp.ReactionEndsAt == TimeSpan.Zero)
                        UpdateVisualState(uid);
                }
            }

            if (!pending)
                RemComp<MetalDetectorPendingVisualComponent>(uid);
        }
    }
}
