// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Power.EntitySystems;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.SS220.Teleport;
using Content.Shared.SS220.Teleport.Systems;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.QuantumPad;

public sealed partial class QuantumPadSystem : EntitySystem
{
    private const string TeleportDelay = "teleport";
    private static readonly ProtoId<TagPrototype> MultitoolTag = "Multitool";
    private static readonly ProtoId<AccessLevelPrototype> ResearchAccess = "Research";

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTeleportSystem _teleport = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<QuantumPadComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<QuantumPadComponent, TeleportRequestEvent>(OnTeleportRequest);
        SubscribeLocalEvent<QuantumPadComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<QuantumPadComponent, ComponentRemove>(OnRemove);
    }

    private void OnInteractUsing(Entity<QuantumPadComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tag.HasTag(args.Used, MultitoolTag))
            return;

        args.Handled = true;
        if (!_access.FindAccessTags(args.User).Contains(ResearchAccess))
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

        if (selected is not { } first || TerminatingOrDeleted(first) || !TryComp<QuantumPadComponent>(first, out var firstPad))
        {
            buffer.SelectedPad = ent.Owner;
            _popup.PopupEntity(Loc.GetString("quantum-pad-selected"), ent, args.User);
            return;
        }

        Unlink((first, firstPad));
        Unlink(ent);
        firstPad.Partner = ent.Owner;
        ent.Comp.Partner = first;
        buffer.SelectedPad = null;

        _popup.PopupEntity(Loc.GetString("quantum-pad-linked"), ent, args.User);
    }

    private void OnTeleportRequest(Entity<QuantumPadComponent> ent, ref TeleportRequestEvent args)
    {
        if (args.Handled || TerminatingOrDeleted(args.Target))
            return;

        if (!TryGetPartner(ent, out var partner))
        {
            _popup.PopupEntity(Loc.GetString("quantum-pad-no-partner"), ent, args.User);
            return;
        }

        var source = Transform(ent);
        var destination = Transform(partner);
        if (!source.Anchored || !destination.Anchored || destination.MapID == MapId.Nullspace ||
            !_power.IsPowered(ent.Owner) || !_power.IsPowered(partner.Owner))
        {
            _popup.PopupEntity(Loc.GetString("quantum-pad-not-ready"), ent, args.User);
            return;
        }

        var target = Transform(args.Target);
        if (source.GridUid is not { } grid || target.GridUid != grid ||
            !TryComp<MapGridComponent>(grid, out var gridComp) || _buckle.IsBuckled(args.Target) ||
            _map.TileIndicesFor(grid, gridComp, target.Coordinates) != _map.TileIndicesFor(grid, gridComp, source.Coordinates))
        {
            _popup.PopupEntity(Loc.GetString("quantum-pad-stand-on-pad"), ent, args.User);
            return;
        }

        if (_useDelay.IsDelayed(ent.Owner, TeleportDelay) || _useDelay.IsDelayed(partner.Owner, TeleportDelay))
        {
            _popup.PopupEntity(Loc.GetString("quantum-pad-recharging"), ent, args.User);
            return;
        }

        if (!_teleport.TryTeleport(ent, args.Target, destination.Coordinates))
            return;

        args.Handled = true;
        _useDelay.TryResetDelay(ent.Owner, id: TeleportDelay);
        _useDelay.TryResetDelay(partner.Owner, id: TeleportDelay);
        _adminLog.Add(LogType.Teleport, $"{ToPrettyString(args.Target):target} teleported from {ToPrettyString(ent):source} to {ToPrettyString(partner):destination}");
    }

    private void OnExamined(Entity<QuantumPadComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(TryGetPartner(ent, out _) ? "quantum-pad-linked" : "quantum-pad-no-partner"));
    }

    private void OnRemove(Entity<QuantumPadComponent> ent, ref ComponentRemove args)
    {
        Unlink(ent);
    }

    private void Unlink(Entity<QuantumPadComponent> ent)
    {
        if (TryGetPartner(ent, out var partner))
            partner.Comp.Partner = null;

        ent.Comp.Partner = null;
    }

    private bool TryGetPartner(Entity<QuantumPadComponent> ent, out Entity<QuantumPadComponent> partner)
    {
        partner = default;
        if (ent.Comp.Partner is not { } uid || uid == ent.Owner || TerminatingOrDeleted(uid) ||
            !TryComp<QuantumPadComponent>(uid, out var component) || component.Partner != ent.Owner)
            return false;

        partner = (uid, component);
        return true;
    }
}
