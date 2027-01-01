// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.Power.Components;
using Content.Server.SS220.SuperMatter.Crystal.Components;
using Content.Shared.Atmos;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.SuperMatter.Ui;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Shared.Configuration;

namespace Content.Server.SS220.SuperMatter.Crystal;

// TODO: cache here data about SM in dictionary of uid
// TODO: handle client request for information like spamming of console etc etc
// TODO: added: Fun!
public sealed partial class SuperMatterSystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private UserInterfaceSystem _userInterface = default!;

    private float _broadcastDelay;
    private readonly HashSet<EntityUid> _observers = new();

    // TODO add shifts counter for not delaminate
    private void InitializeDatabase()
    {
        Subs.CVar(_config, CCVars220.SuperMatterUpdateNetworkDelay, (x) => _broadcastDelay = x, true);

        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, MapInitEvent>(OnObserverReceiverMapInit);
        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, MetaFlagRemoveAttemptEvent>(OnFlagObserverReceiverRemoveAttempt);
        SubscribeLocalEvent<SuperMatterObserverComponent, ComponentStartup>(OnObserverStartup);
        SubscribeLocalEvent<SuperMatterObserverComponent, ComponentShutdown>(OnObserverShutdown);
        SubscribeLocalEvent<StationAiHeldComponent, ExpandPvsEvent>(OnAiExpandPvs);
    }

    private void OnObserverReceiverMapInit(Entity<SuperMatterObserverReceiverComponent> observer, ref MapInitEvent _)
    {
        _metaData.SetFlag(observer.Owner, MetaDataFlags.PvsPriority, true);
    }

    private void OnFlagObserverReceiverRemoveAttempt(Entity<SuperMatterObserverReceiverComponent> observer, ref MetaFlagRemoveAttemptEvent args)
    {
        args.ToRemove &= ~MetaDataFlags.PvsPriority;
    }

    private void OnObserverStartup(Entity<SuperMatterObserverComponent> observer, ref ComponentStartup args)
    {
        _observers.Add(observer.Owner);
    }

    private void OnObserverShutdown(Entity<SuperMatterObserverComponent> observer, ref ComponentShutdown args)
    {
        _observers.Remove(observer.Owner);
    }

    private void OnAiExpandPvs(Entity<StationAiHeldComponent> ai, ref ExpandPvsEvent args)
    {
        if (!_userInterface.IsUiOpen(ai.Owner, SuperMatterObserverUiKey.Key, ai.Owner) ||
            Transform(ai.Owner).GridUid is not { } grid)
        {
            return;
        }

        foreach (var observer in _observers)
        {
            // The client looks for physical observers directly parented to this grid.
            if (Transform(observer).ParentUid != grid ||
                !TryComp<ApcPowerReceiverComponent>(observer, out var power) ||
                !power.Powered)
            {
                continue;
            }

            args.Entities ??= new();
            args.Entities.Add(observer);
        }
    }

    public void BroadcastData(Entity<SuperMatterComponent> crystal)
    {
        var (uid, comp) = crystal;

        var matterDerv = comp.MatterDervAccumulator / comp.UpdatesBetweenBroadcast;
        var internalEnergyDerv = comp.InternalEnergyDervAccumulator / comp.UpdatesBetweenBroadcast;
        var pressure = comp.PressureAccumulator / comp.UpdatesBetweenBroadcast;
        comp.Name ??= MetaData(crystal.Owner).EntityName;
        Dictionary<Gas, float> gasRatios = new();

        foreach (var gas in Enum.GetValues<Gas>())
        {
            gasRatios.Add(gas, comp.AccumulatedGasesMoles[gas] / comp.AccumulatedGasesMoles.Values.Sum());
        }
        var totalMoles = comp.AccumulatedGasesMoles.Values.Sum() / comp.UpdatesBetweenBroadcast;
        // just in case...
        if (!HasComp<TransformComponent>(uid))
        {
            Log.Error($" Tried to get TransformComp of {ToPrettyString(crystal)}, but it hasnt it");
            return;
        }

        var ev = new SuperMatterStateUpdate(uid.Id, GetNetEntity(Transform(uid).GridUid), comp.Activated,
                                            comp.Name, GetIntegrity(comp), pressure, comp.Temperature,
                                            (comp.Matter, matterDerv),
                                            (comp.InternalEnergy, internalEnergyDerv),
                                            gasRatios, totalMoles,
                                            (comp.IsDelaminate, comp.TimeOfDelamination));
        RaiseNetworkEvent(ev);

        comp.MatterDervAccumulator = 0;
        comp.InternalEnergyDervAccumulator = 0;
        comp.UpdatesBetweenBroadcast = 0;
        comp.PressureAccumulator = 0;
        ZeroGasMolesAccumulator(comp);
    }

    private void AddGasesToAccumulator(SuperMatterComponent smComp, GasMixture gasMixture)
    {
        foreach (var gas in Enum.GetValues<Gas>())
        {
            smComp.AccumulatedGasesMoles[gas] += gasMixture.GetMoles((int)gas);
        }
    }

    private void InitGasMolesAccumulator(SuperMatterComponent smComp)
    {
        foreach (var gas in Enum.GetValues<Gas>())
        {
            smComp.AccumulatedGasesMoles.Add(gas, 0f);
        }
    }

    private void ZeroGasMolesAccumulator(SuperMatterComponent smComp)
    {
        foreach (var gas in Enum.GetValues<Gas>())
        {
            smComp.AccumulatedGasesMoles[gas] = 0;
        }
    }
}
