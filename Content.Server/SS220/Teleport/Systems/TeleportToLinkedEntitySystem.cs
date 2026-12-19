// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Teleport.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.SS220.Teleport;
using Content.Shared.SS220.Teleport.Systems;
using Robust.Shared.Map;

namespace Content.Server.SS220.Teleport.Systems;

public sealed partial class TeleportToLinkedEntitySystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedTeleportSystem _teleport = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TeleportToLinkedEntityComponent, TeleportRequestEvent>(OnTeleportRequest);
        SubscribeLocalEvent<TeleportToLinkedEntityComponent, ComponentRemove>(OnRemove);
    }

    /// <summary>
    ///     Links two live teleporters in both directions, clearing any previous reciprocal links.
    /// </summary>
    public bool TryLinkPair(Entity<TeleportToLinkedEntityComponent?> first, Entity<TeleportToLinkedEntityComponent?> second)
    {
        if (first.Owner == second.Owner || TerminatingOrDeleted(first.Owner) || TerminatingOrDeleted(second.Owner) ||
            !Resolve(first.Owner, ref first.Comp, logMissing: false) ||
            !Resolve(second.Owner, ref second.Comp, logMissing: false))
            return false;

        Unlink((first.Owner, first.Comp));
        Unlink((second.Owner, second.Comp));
        first.Comp.Destination = second.Owner;
        second.Comp.Destination = first.Owner;
        return true;
    }

    /// <summary>
    ///     Resolves the currently linked entity, including links to entities on other maps.
    /// </summary>
    public bool TryGetDestination(Entity<TeleportToLinkedEntityComponent?> ent, out EntityUid destination)
    {
        destination = EntityUid.Invalid;
        if (!Resolve(ent.Owner, ref ent.Comp, logMissing: false) ||
            ent.Comp.Destination is not { } linked || linked == ent.Owner || TerminatingOrDeleted(linked))
            return false;

        destination = linked;
        return true;
    }

    private void OnTeleportRequest(Entity<TeleportToLinkedEntityComponent> ent, ref TeleportRequestEvent args)
    {
        if (args.Handled || !TryGetDestination((ent.Owner, ent.Comp), out var linked))
            return;

        var destination = Transform(linked);
        if (destination.MapID == MapId.Nullspace || !_teleport.TryTeleport(ent, args.Target, destination.Coordinates, args.User))
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Teleport, $"{ToPrettyString(args.User):user} used {ToPrettyString(ent):source} to teleport {ToPrettyString(args.Target):target} to {ToPrettyString(linked):destination}");
    }

    private void OnRemove(Entity<TeleportToLinkedEntityComponent> ent, ref ComponentRemove args)
    {
        Unlink(ent);
    }

    private void Unlink(Entity<TeleportToLinkedEntityComponent> ent)
    {
        if (ent.Comp.Destination is { } linked && TryComp<TeleportToLinkedEntityComponent>(linked, out var partner) &&
            partner.Destination == ent.Owner)
            partner.Destination = null;

        ent.Comp.Destination = null;
    }
}
