// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Teleport.Components;
using Content.Shared.SS220.Teleport.Triggers;
using Robust.Shared.Audio.Systems;

namespace Content.Shared.SS220.Teleport.Systems;

public sealed partial class DeleteTeleporterOnUseSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DeleteTeleporterOnUseComponent, TeleportUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<DeleteTeleporterOnUseComponent, TargetTeleportedEvent>(OnTargetTeleported);
    }

    private void OnUseAttempt(Entity<DeleteTeleporterOnUseComponent> ent, ref TeleportUseAttemptEvent args)
    {
        // Queueing deletion does not prevent another impact in the same tick.
        if (ent.Comp.RemainingUses <= 0)
            args.Cancelled = true;
    }

    private void OnTargetTeleported(Entity<DeleteTeleporterOnUseComponent> ent, ref TargetTeleportedEvent args)
    {
        // The food system consumes the portion for an ingestion-triggered teleport.
        if (TryComp<IngestedTeleportTriggerComponent>(ent, out var ingestion) && ingestion.InProgress)
            return;

        ent.Comp.RemainingUses--;

        if (ent.Comp.RemainingUses > 0)
            return;

        _audio.PlayPredicted(ent.Comp.DeleteSound, ent, args.Target);

        PredictedQueueDel(ent);
    }
}
