// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Popups;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Teleport.Triggers;

/// <summary>
/// Dispatches immediate server requests for hand use, ingestion and thrown impacts.
/// </summary>
public sealed partial class TeleportTriggerSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>
    /// Requests an immediate server teleport after checking TeleportUseAttemptEvent.
    /// Returns true only if a provider moved the target. A cancelled attempt stays silent.
    /// </summary>
    public bool TryRequestTeleport(EntityUid teleporter, TeleportRequestEvent request, LocId? failureMessage = null)
    {
        if (_net.IsClient || TerminatingOrDeleted(teleporter) || TerminatingOrDeleted(request.Target))
            return false;

        var attempt = new TeleportUseAttemptEvent(request.Target, request.User);
        RaiseLocalEvent(teleporter, ref attempt);
        if (attempt.Cancelled)
            return false;

        RaiseLocalEvent(teleporter, ref request);
        if (!request.Handled && failureMessage is { } message)
            _popup.PopupEntity(Loc.GetString(message), request.User, request.User);

        return request.Handled;
    }
}
