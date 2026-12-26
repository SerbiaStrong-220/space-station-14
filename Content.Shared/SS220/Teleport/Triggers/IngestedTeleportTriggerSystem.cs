// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Nutrition;
using Content.Shared.SS220.Teleport.Systems;

namespace Content.Shared.SS220.Teleport.Triggers;

/// <summary>
/// Requests teleportation after ingestion, independently of the destination provider.
/// </summary>
public sealed partial class IngestedTeleportTriggerSystem : EntitySystem
{
    [Dependency] private SharedTeleportSystem _teleport = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IngestedTeleportTriggerComponent, IngestedEvent>(OnIngested);
    }

    private void OnIngested(Entity<IngestedTeleportTriggerComponent> ent, ref IngestedEvent args)
    {
        if (args.Split.Volume <= 0)
            return;

        var request = new TeleportRequestEvent(args.Target, args.User)
        {
            FixedDistance = ent.Comp.Distance,
            PreserveUses = true,
        };
        _teleport.TryRequestTeleport(ent, request);
    }
}
