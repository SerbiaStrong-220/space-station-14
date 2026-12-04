// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.QuantumPad;
using Content.Shared.SS220.Teleport;

namespace Content.Server.SS220.QuantumPad;

public sealed partial class QuantumPadTeleportTriggerSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<QuantumPadTeleportTriggerComponent, QuantumPadTeleportMessage>(OnTeleportButtonPressed);
    }

    private void OnTeleportButtonPressed(Entity<QuantumPadTeleportTriggerComponent> ent, ref QuantumPadTeleportMessage args)
    {
        if (!QuantumPadUiKey.Key.Equals(args.UiKey))
            return;

        var actor = args.Actor;
        var attempt = new TeleportUseAttemptEvent(actor, actor);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        var request = new TeleportRequestEvent(actor, actor);
        RaiseLocalEvent(ent, ref request);
        if (request.Handled)
            _ui.CloseUi(ent.Owner, QuantumPadUiKey.Key, actor);
    }
}
