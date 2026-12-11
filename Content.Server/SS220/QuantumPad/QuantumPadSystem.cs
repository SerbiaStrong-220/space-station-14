// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Power.EntitySystems;
using Content.Server.SS220.Teleport.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Buckle;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.SS220.Teleport;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Robust.Shared.Map.Components;

namespace Content.Server.SS220.QuantumPad;

public sealed partial class QuantumPadSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TeleportToLinkedEntitySystem _linkedTeleport = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<QuantumPadComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<QuantumPadComponent, TeleportUseAttemptEvent>(OnTeleportUseAttempt);
        SubscribeLocalEvent<QuantumPadComponent, TargetTeleportedEvent>(OnTargetTeleported);
        SubscribeLocalEvent<QuantumPadComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInteractUsing(Entity<QuantumPadComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tag.HasTag(args.Used, ent.Comp.LinkToolTag))
            return;

        args.Handled = true;
        if (!_access.FindAccessTags(args.User).Contains(ent.Comp.LinkAccess))
        {
            _popup.PopupEntity(Loc.GetString("quantum-pad-link-access-denied"), ent, args.User);
            return;
        }

        var buffer = EnsureComp<QuantumPadLinkBufferComponent>(args.Used);
        var selected = buffer.SelectedPad;
        if (selected == ent.Owner)
        {
            buffer.SelectedPad = null;
            _popup.PopupEntity(Loc.GetString("quantum-pad-selection-cleared"), ent, args.User);
            return;
        }

        if (selected is not { } first || !HasComp<QuantumPadComponent>(first) || !_linkedTeleport.TryLinkPair(first, ent.Owner))
        {
            buffer.SelectedPad = ent.Owner;
            _popup.PopupEntity(Loc.GetString("quantum-pad-selected"), ent, args.User);
            return;
        }

        buffer.SelectedPad = null;

        _popup.PopupEntity(Loc.GetString("quantum-pad-linked"), ent, args.User);
    }

    private void OnTeleportUseAttempt(Entity<QuantumPadComponent> ent, ref TeleportUseAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (TerminatingOrDeleted(args.Target))
        {
            args.Cancelled = true;
            return;
        }

        if (!TryGetPartner(ent, out var partner))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("quantum-pad-no-partner"), ent, args.User);
            return;
        }

        if (GetTeleportFailure(ent, partner, args.Target) is { } failure)
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString(failure), ent, args.User);
        }
    }

    private void OnTargetTeleported(Entity<QuantumPadComponent> ent, ref TargetTeleportedEvent args)
    {
        _useDelay.TryResetDelay(ent.Owner, id: ent.Comp.TeleportDelayId);
        if (TryGetPartner(ent, out var partner))
            _useDelay.TryResetDelay(partner.Owner, id: partner.Comp.TeleportDelayId);
    }

    private LocId? GetTeleportFailure(Entity<QuantumPadComponent> ent, Entity<QuantumPadComponent> partner, EntityUid target)
    {
        var source = Transform(ent);
        var destination = Transform(partner);
        if (!source.Anchored || !destination.Anchored)
            return "quantum-pad-not-anchored";

        if (!_power.IsPowered(ent.Owner) || !_power.IsPowered(partner.Owner))
            return "quantum-pad-no-power";

        // Anchored pads are parented to their grids.
        var sourceGrid = source.ParentUid;
        var sourceGridComp = Comp<MapGridComponent>(sourceGrid);
        var targetTransform = Transform(target);
        if (targetTransform.GridUid != sourceGrid ||
            _map.TileIndicesFor(sourceGrid, sourceGridComp, targetTransform.Coordinates) !=
            _map.TileIndicesFor(sourceGrid, sourceGridComp, source.Coordinates))
            return "quantum-pad-stand-on-pad";

        if (_buckle.IsBuckled(target))
            return "quantum-pad-buckled";

        if (_useDelay.IsDelayed(ent.Owner, ent.Comp.TeleportDelayId) ||
            _useDelay.IsDelayed(partner.Owner, partner.Comp.TeleportDelayId))
            return "quantum-pad-recharging";

        return null;
    }

    private void OnExamined(Entity<QuantumPadComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(TryGetPartner(ent, out _) ? "quantum-pad-linked" : "quantum-pad-no-partner"));
    }

    private bool TryGetPartner(Entity<QuantumPadComponent> ent, out Entity<QuantumPadComponent> partner)
    {
        partner = default;
        if (!_linkedTeleport.TryGetDestination(ent.Owner, out var uid) ||
            !TryComp<QuantumPadComponent>(uid, out var component) ||
            !_linkedTeleport.TryGetDestination(uid, out var reverse) || reverse != ent.Owner)
            return false;

        partner = (uid, component);
        return true;
    }
}
