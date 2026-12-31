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
        comp.DisabledUntil += args.PausedTime;
        if (comp.ReactionEndsAt != TimeSpan.Zero)
            comp.ReactionEndsAt += args.PausedTime;
        if (comp.NextFeedback != TimeSpan.Zero)
            comp.NextFeedback += args.PausedTime;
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
        ent.Comp.ReactionEndsAt = TimeSpan.Zero;
        ent.Comp.PowerLostAt = null;
        if (!args.Powered && ent.Comp.SwitchedOn && Transform(ent).Anchored)
        {
            ent.Comp.PowerLostAt = _timing.CurTime;
            EnsureComp<MetalDetectorPendingVisualComponent>(ent.Owner);
        }

        UpdateVisualState(ent.Owner);
        if (args.Powered)
            ReactToVisitors(ent);
    }

    private void UpdateOperation(Entity<MetalDetectorComponent> ent)
    {
        var running = ent.Comp.SwitchedOn && Transform(ent).Anchored;
        _power.SetLoad(ent.Owner, running ? ent.Comp.PoweredLoad : 0f);
        if (!running)
        {
            ent.Comp.PowerLostAt = null;
            ent.Comp.ReactionEndsAt = TimeSpan.Zero;
        }

        UpdateVisualState(ent.Owner);
        if (running)
            ReactToVisitors(ent);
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

        UpdateOperation(ent);

        args.Handled = true;
    }

    /// <summary>
    /// Shows the current state on examine so a dead gate does not look broken.
    /// </summary>
    private void OnExamined(Entity<MetalDetectorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (!ent.Comp.SwitchedOn || !Transform(ent).Anchored)
            args.PushMarkup(Loc.GetString(ent.Comp.ExamineOff));
        else if (!_power.IsPowered(ent.Owner))
            args.PushMarkup(Loc.GetString(ent.Comp.ExamineNoPower));
    }

    /// <summary>
    /// Idle sprite depends on the switch and the APC; the alarm resets it when they end.
    /// </summary>
    private void UpdateVisualState(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<MetalDetectorComponent>(uid, out var comp))
            return;

        SetVisualState(uid, GetIdleVisual(uid, comp));
    }

    private MetalDetectorVisualState GetIdleVisual(EntityUid uid, MetalDetectorComponent comp)
    {
        if (!comp.SwitchedOn || !Transform(uid).Anchored)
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
            if (comp.ReactionEndsAt != TimeSpan.Zero && now >= comp.ReactionEndsAt)
            {
                comp.ReactionEndsAt = TimeSpan.Zero;
                UpdateVisualState(uid);
            }

            if (comp.PowerLostAt is { } lost && now - lost >= comp.EmergencyGlowDuration)
            {
                comp.PowerLostAt = null;
                UpdateVisualState(uid);
            }

            if (comp.DisabledUntil is { } deadline && now >= deadline)
            {
                comp.DisabledUntil = null;
                ReactToVisitors((uid, comp));
            }

            if (comp.ReactionEndsAt == TimeSpan.Zero && comp.PowerLostAt == null && comp.DisabledUntil == null)
                RemComp<MetalDetectorPendingVisualComponent>(uid);
        }
    }
}
