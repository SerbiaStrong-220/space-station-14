// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Station.Components;
using Content.Shared.Station.Components;
using Content.Shared.Warps;

namespace Content.Server.Teleportation;

public sealed partial class TeleportLocationsSystem
{
    /// <summary>
    /// Scrolls may target warp points anywhere on a map containing the main grids of a gameplay station.
    /// Rechecked on use because a point or station can change maps after the menu is opened.
    /// </summary>
    private bool IsStationTeleportPoint(EntityUid uid, WarpPointComponent warp)
    {
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            return false;

        if (string.IsNullOrWhiteSpace(warp.Location))
            return false;

        var destinationMap = Transform(uid).MapUid;
        if (destinationMap == null)
            return false;

        if (_whitelist.IsWhitelistPass(warp.Blacklist, uid))
            return false;

        var grids = EntityQueryEnumerator<BecomesStationComponent, StationMemberComponent, TransformComponent>();
        while (grids.MoveNext(out var gridUid, out _, out var member, out var xform))
        {
            if (xform.MapUid == destinationMap
                && !EntityManager.IsQueuedForDeletion(gridUid)
                && !TerminatingOrDeleted(member.Station)
                && HasComp<StationEventEligibleComponent>(member.Station)
                && HasComp<StationDataComponent>(member.Station))
            {
                return true;
            }
        }

        return false;
    }
}
