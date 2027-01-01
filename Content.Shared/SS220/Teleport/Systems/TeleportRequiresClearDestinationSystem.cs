// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.SS220.Teleport.Components;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Teleport.Systems;

public sealed partial class TeleportRequiresClearDestinationSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TeleportRequiresClearDestinationComponent, TeleportDestinationAttemptEvent>(OnDestinationAttempt);
    }

    private void OnDestinationAttempt(Entity<TeleportRequiresClearDestinationComponent> ent, ref TeleportDestinationAttemptEvent args)
    {
        if (args.Cancelled || !_turf.TryGetTileRef(args.Destination, out var tile) ||
            !_turf.IsTileBlocked(tile.Value, ent.Comp.CollisionMask))
            return;

        args.Cancelled = true;
        if (_net.IsServer && ent.Comp.BlockedPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), ent, args.User);
    }
}
