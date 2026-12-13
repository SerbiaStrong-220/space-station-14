// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Gibbing;
using Content.Shared.Trigger.Systems;

namespace Content.Server.SS220.Nucleation;

public sealed partial class NucleationSystem : EntitySystem
{
    [Dependency] private TriggerSystem _trigger = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NucleationDeathComponent, GibbedBeforeDeletionEvent>(OnGibbed);
    }

    private void OnGibbed(Entity<NucleationDeathComponent> ent, ref GibbedBeforeDeletionEvent args)
    {
        if (ent.Comp.GibTriggered)
            return;

        ent.Comp.GibTriggered = true;
        _trigger.Trigger(ent, key: "NucleationGib", predicted: false);
    }
}
