// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Teleport;
using Content.Shared.SS220.Teleport.Triggers;

namespace Content.Server.SS220.Teleport.Triggers;

public sealed partial class UserInterfaceTeleportTriggerSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<UserInterfaceTeleportTriggerComponent, UserInterfaceTeleportMessage>(OnTeleportButtonPressed);
    }

    private void OnTeleportButtonPressed(Entity<UserInterfaceTeleportTriggerComponent> ent, ref UserInterfaceTeleportMessage args)
    {
        if (!ent.Comp.UiKey.Equals(args.UiKey))
            return;

        var actor = args.Actor;
        var attempt = new TeleportUseAttemptEvent(actor, actor);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        var request = new TeleportRequestEvent(actor, actor);
        RaiseLocalEvent(ent, ref request);
        if (request.Handled)
            _ui.CloseUi(ent.Owner, ent.Comp.UiKey, actor);
    }
}
