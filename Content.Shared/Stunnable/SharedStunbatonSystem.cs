using Content.Shared.ActionBlocker;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Shared.Stunnable;

public abstract partial class SharedStunbatonSystem : EntitySystem //SS220-stunbaton-charge
{
    //SS220-stunbaton-charge begin
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedBatterySystem _chargeBattery = default!;
    //SS220-stunbaton-charge end

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StunbatonComponent, ItemToggleActivateAttemptEvent>(TryTurnOn);
        SubscribeLocalEvent<StunbatonComponent, ItemToggleDeactivateAttemptEvent>(TryTurnOff);
    }

    protected virtual void TryTurnOn(Entity<StunbatonComponent> entity, ref ItemToggleActivateAttemptEvent args)
    {
        if (args.User != null && !_actionBlocker.CanComplexInteract(args.User.Value)) {
            args.Cancelled = true;
            return;
        }

        //SS220-stunbaton-charge begin
        if (!TryComp<BatteryComponent>(entity, out var battery) ||
            _chargeBattery.GetCharge((entity, battery)) < entity.Comp.EnergyPerUse)
        {
            args.Cancelled = true;
        }
        //SS220-stunbaton-charge end
    }

    protected virtual void TryTurnOff(Entity<StunbatonComponent> entity, ref ItemToggleDeactivateAttemptEvent args)
    {
        if (args.User != null && !_actionBlocker.CanComplexInteract(args.User.Value)) {
            args.Cancelled = true;
            return;
        }
    }
}
