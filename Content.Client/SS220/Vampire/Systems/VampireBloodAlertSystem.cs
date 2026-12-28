// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Alerts;
using Content.Shared.SS220.Vampire.Components;

namespace Content.Client.SS220.Vampire.Systems;

public sealed partial class VampireBloodAlertSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VampireBloodAlertComponent, GetAlertTooltipDescriptionEvent>(OnGetTooltipDescription);
    }

    private void OnGetTooltipDescription(Entity<VampireBloodAlertComponent> ent, ref GetAlertTooltipDescriptionEvent args)
    {
        if (args.ExtraDescription != null || args.Alert.ID != "VampirePhylactery")
            return;

        args.ExtraDescription = Loc.GetString("vampire-alert-amount",
            ("current", ent.Comp.Amount), ("max", ent.Comp.Capacity));
    }
}
