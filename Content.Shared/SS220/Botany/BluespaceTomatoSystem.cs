// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.SS220.Teleport;
using Content.Shared.SS220.Teleport.Triggers;

namespace Content.Shared.SS220.Botany;

public sealed partial class BluespaceTomatoSystem : EntitySystem
{
    [Dependency] private TeleportTriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BluespaceTomatoComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<BluespaceTomatoComponent, UseInHandEvent>(OnUse, before: [typeof(IngestionSystem)]);
    }

    private void OnMapInit(Entity<BluespaceTomatoComponent> ent, ref MapInitEvent args)
    {
        // FoodBlueTomato inherits both input routes from FoodInjectableBase.
        RemComp<RefillableSolutionComponent>(ent);
        RemComp<InjectableSolutionComponent>(ent);
    }

    private void OnUse(Entity<BluespaceTomatoComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var request = new TeleportRequestEvent(args.User, args.User);
        _trigger.TryRequestTeleport(ent, request, "bluespace-tomato-no-safe-location");
    }
}
