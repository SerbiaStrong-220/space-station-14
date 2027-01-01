// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Nutrition;

namespace Content.Shared.SS220.Teleport.Triggers;

/// <summary>
/// Requests teleportation after ingestion, independently of the destination provider.
/// </summary>
public sealed partial class IngestedTeleportTriggerSystem : EntitySystem
{
    [Dependency] private TeleportTriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IngestedTeleportTriggerComponent, IngestedEvent>(OnIngested);
    }

    private void OnIngested(Entity<IngestedTeleportTriggerComponent> ent, ref IngestedEvent args)
    {
        if (args.Split.Volume <= 0 || ent.Comp.InProgress)
            return;

        var request = new TeleportRequestEvent(args.Target, args.User)
        {
            FixedDistance = ent.Comp.Distance,
        };

        ent.Comp.InProgress = true;
        try
        {
            _trigger.TryRequestTeleport(ent, request);
        }
        finally
        {
            ent.Comp.InProgress = false;
        }
    }
}
