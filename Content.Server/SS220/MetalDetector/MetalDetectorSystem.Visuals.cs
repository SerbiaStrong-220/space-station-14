// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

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
    private void InitializeVisuals()
    {
        SubscribeLocalEvent<MetalDetectorComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<MetalDetectorComponent, ActivateInWorldEvent>(OnActivate);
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
        }
        else
        {
            // The amber emergency lights burn for a few seconds after the APC is gone, then the gate goes dark.
            ent.Comp.PowerLostAt = _timing.CurTime;
            Timer.Spawn(ent.Comp.EmergencyGlowDuration, () => OnEmergencyTimeout(ent.Owner));
        }

        UpdateVisualState(ent.Owner);
    }

    private void OnEmergencyTimeout(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid))
            UpdateVisualState(uid);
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
            _popup.PopupEntity(Loc.GetString("metaldetector-popup-no-access"), ent.Owner, args.User, PopupType.MediumCaution);
            args.Handled = true;
            return;
        }

        ent.Comp.SwitchedOn = !ent.Comp.SwitchedOn;
        _audio.PlayPvs(ent.Comp.SwitchSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString(ent.Comp.SwitchedOn
            ? "metaldetector-popup-switched-on"
            : "metaldetector-popup-switched-off"), ent.Owner, args.User, PopupType.Medium);

        UpdateVisualState(ent.Owner);
        args.Handled = true;
    }

    /// <summary>
    /// Idle sprite depends on the switch and the APC.
    /// </summary>
    private void UpdateVisualState(EntityUid uid)
    {
        if (!TryComp<MetalDetectorComponent>(uid, out var comp))
            return;

        SetVisualState(uid, GetIdleVisual(uid, comp));
    }

    private MetalDetectorVisualState GetIdleVisual(EntityUid uid, MetalDetectorComponent comp)
    {
        if (!comp.SwitchedOn)
            return MetalDetectorVisualState.Off;

        if (!_power.IsPowered(uid))
        {
            return InEmergency(comp.PowerLostAt, comp)
                ? MetalDetectorVisualState.NoPower
                : MetalDetectorVisualState.Off;
        }

        return MetalDetectorVisualState.Normal;
    }

    private bool InEmergency(TimeSpan? since, MetalDetectorComponent comp)
    {
        return since is { } start && _timing.CurTime - start < comp.EmergencyGlowDuration;
    }

    private void ResetVisualState(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !HasComp<MetalDetectorComponent>(uid))
            return;

        // Both the alarm and the secret discharge are temporary; the gate idles with its normal sprite.
        UpdateVisualState(uid);
    }
}
