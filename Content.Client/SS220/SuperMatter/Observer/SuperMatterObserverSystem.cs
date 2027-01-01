// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Power.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Content.Shared.SS220.SuperMatter.Ui;
using Content.Client.SS220.SuperMatter.Ui;
using Robust.Shared.Timing;
using Content.Shared.SS220.SuperMatter.Observer;
using Content.Client.UserInterface.Fragments;
using Content.Client.SS220.Cartridges;
using Robust.Shared.Random;
using Robust.Shared.Configuration;
using Content.Shared.SS220.CCVars;

namespace Content.Client.SS220.SuperMatter.Observer;
// It isn't a warCrime if you make shittyCode... kinda...

public sealed partial class SuperMatterObserverSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _userInterface = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private IConfigurationManager _config = default!;

    // 120 like 2 minutes with update rate 1 sec
    public const int MAX_CACHED_AMOUNT = 120;

    private const float RandomEventChance = 0.02f;

    private float _updateDelay = 1f;
    private TimeSpan _nextUpdateTime;
    private readonly HashSet<Entity<SuperMatterObserverComponent>> _observerEntities = new();
    private readonly HashSet<EntityUid> _smReceiverUIOwnersToInit = new();
    private readonly List<EntityUid> _receiverInitBuffer = new();
    private readonly HashSet<Entity<SuperMatterObserverVisualReceiverComponent>> _visualReceivers = new();
    private readonly HashSet<Entity<SuperMatterObserverReceiverComponent>> _receivers = new();
    private readonly SortedList<int, EntityUid> _processedReceivers = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, BoundUIOpenedEvent>(OnReceiverBoundUIOpened);
        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, BoundUIClosedEvent>(OnReceiverBoundUIClosed);
        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, ComponentShutdown>(OnReceiverShutdown);

        SubscribeNetworkEvent<SuperMatterStateUpdate>(OnCrystalUpdate);
        SubscribeNetworkEvent<SuperMatterStateDeleted>(OnCrystalDelete);

        Subs.CVar(_config, CCVars220.SuperMatterUpdateNetworkDelay, OnDelayChanged, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_smReceiverUIOwnersToInit.Count == 0 || _gameTiming.CurTime <= _nextUpdateTime)
            return;

        // kinda simulate servers and clients working
        _nextUpdateTime = _gameTiming.CurTime + TimeSpan.FromSeconds(_updateDelay);

        _receiverInitBuffer.AddRange(_smReceiverUIOwnersToInit);
        foreach (var smReceiverOwner in _receiverInitBuffer)
        {
            if (!TryComp(smReceiverOwner, out TransformComponent? xform) || xform.GridUid is not { } grid)
                continue;

            _entityLookup.GetChildEntities(grid, _observerEntities);
            foreach (var (observerUid, _) in _observerEntities)
            {
                if (TryComp<ApcPowerReceiverComponent>(observerUid, out var powerReceiver)
                    && powerReceiver.Powered)
                {
                    if (TrySendToUIState(smReceiverOwner,
                            new SuperMatterObserverInitState(new List<Entity<SuperMatterObserverComponent>>(_observerEntities))))
                        _smReceiverUIOwnersToInit.Remove(smReceiverOwner);
                    break;
                }
            }

            _observerEntities.Clear();
        }

        _receiverInitBuffer.Clear();
    }

    private void OnCrystalUpdate(SuperMatterStateUpdate args)
    {
        // store values to simulate real working data observer&collectors manufacture
        if (args.SMGridId == null)
            return;

        _entityLookup.GetChildEntities(GetEntity(args.SMGridId.Value), _observerEntities);
        foreach (var observerEnt in _observerEntities)
        {
            // To make possible many SMs on different grids
            var (observerUid, observerComp) = observerEnt;
            if (!HasComp<TransformComponent>(observerUid))
                continue;

            if (Transform(observerUid).GridUid != GetEntity(args.SMGridId))
                continue;

            // still it will store without power, cause, you know... caching =)
            observerComp.Names[args.Id] = args.Name;
            observerComp.DelaminationStatuses[args.Id] = args.Delaminate;

            if (!observerComp.Integrities.ContainsKey(args.Id))
            {
                observerComp.Integrities[args.Id] = new();
                observerComp.Pressures[args.Id] = new();
                observerComp.Temperatures[args.Id] = new();
                observerComp.Matters[args.Id] = new();
                observerComp.InternalEnergy[args.Id] = new();
            }

            AddToCacheList(observerComp.Integrities[args.Id], args.Integrity);
            AddToCacheList(observerComp.Pressures[args.Id], args.Pressure);
            AddToCacheList(observerComp.Temperatures[args.Id], args.Temperature);
            AddToCacheList(observerComp.Matters[args.Id], args.Matter);
            AddToCacheList(observerComp.InternalEnergy[args.Id], args.InternalEnergy);

            // here dispatches events to sprites of SM itself
            _entityLookup.GetChildEntities(GetEntity(args.SMGridId.Value), _visualReceivers);
            var state = GetVisualState(args);

            if (_robustRandom.Prob(RandomEventChance))
                state = SuperMatterVisualState.RandomEvent;

            foreach (var visualReceiver in _visualReceivers)
            {
                _appearanceSystem.SetData(visualReceiver.Owner, SuperMatterVisuals.VisualState, state);
            }

            // check if console has power
            if (!(TryComp<ApcPowerReceiverComponent>(observerUid, out var powerReceiver)
                && powerReceiver.Powered))
                continue;
            // Send updateStates for opened UIs and panels

            // think of the same way as with _observerEntities, but will have problems if SMObserver will be on other maps etc
            _entityLookup.GetEntitiesOnMap(Transform(observerUid).MapID, _receivers);
            // logic
            foreach (var receiver in _receivers)
            {
                if (_processedReceivers.ContainsKey(receiver.Owner.Id))
                    continue;
                if (TrySendToUIState(receiver.Owner, new SuperMatterObserverUpdateState(args.Id, args.Name, _updateDelay, args.Integrity, args.Pressure,
                                                                                      args.Temperature, args.Matter, args.InternalEnergy, args.GasRatios, args.TotalMoles, args.Delaminate)))
                    _processedReceivers.Add(receiver.Owner.Id, receiver.Owner);
            }
            _receivers.Clear();
        }

        _observerEntities.Clear();
        _processedReceivers.Clear();
    }

    private void OnCrystalDelete(SuperMatterStateDeleted args)
    {
        var enumerator = EntityQuery<SuperMatterObserverComponent>();
        foreach (var observerComp in enumerator)
        {
            TryDeleteData(args.ID, observerComp);
        }
    }

    private void OnDelayChanged(float delay)
    {
        _updateDelay = delay;
    }

    private void OnReceiverBoundUIOpened(Entity<SuperMatterObserverReceiverComponent> entity, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not SuperMatterObserverUiKey.Key || args.Actor != _player.LocalEntity)
            return;

        _smReceiverUIOwnersToInit.Add(entity.Owner);
    }

    private void OnReceiverBoundUIClosed(Entity<SuperMatterObserverReceiverComponent> entity, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is not SuperMatterObserverUiKey.Key || args.Actor != _player.LocalEntity)
            return;

        _smReceiverUIOwnersToInit.Remove(entity.Owner);
    }

    private void OnReceiverShutdown(Entity<SuperMatterObserverReceiverComponent> entity, ref ComponentShutdown args)
    {
        _smReceiverUIOwnersToInit.Remove(entity.Owner);
    }

    private void AddToCacheList<T>(List<T> listToAdd, T value)
    {
        if (listToAdd.Count == MAX_CACHED_AMOUNT)
            listToAdd.RemoveAt(0);
        listToAdd.Add(value);
    }

    private void TryDeleteData(int id, SuperMatterObserverComponent comp)
    {
        comp.Names.Remove(id);
        comp.Integrities.Remove(id);
        comp.Pressures.Remove(id);
        comp.Temperatures.Remove(id);
        comp.Matters.Remove(id);
        comp.InternalEnergy.Remove(id);
        comp.DelaminationStatuses.Remove(id);
    }

    private bool TrySendToUIState(EntityUid uid, BoundUserInterfaceState state)
    {
        if (_userInterface.TryGetOpenUi(uid, SuperMatterObserverUiKey.Key, out var bui)
            && bui is SuperMatterObserverBUI { IsOpened: true } smBui)
        {
            smBui.DirectUpdateState(state);
            return true;
        }

        if (TryComp<UIFragmentComponent>(uid, out var uiFragment)
            && uiFragment.Ui is SupermatterObserverUi smOUi)
        {
            switch (state)
            {
                case SuperMatterObserverInitState:
                    smOUi?.UpdateState(state);
                    return true;
                case SuperMatterObserverUpdateState:
                    if (!smOUi.IsInitd)
                    {
                        _smReceiverUIOwnersToInit.Add(uid);
                        return false;
                    }
                    smOUi?.UpdateState(state);
                    return true;
            }
        }
        return false;
    }

    private SuperMatterVisualState GetVisualState(SuperMatterStateUpdate args)
    {
        if (!args.IsActive)
            return SuperMatterVisualState.UnActiveState;
        if (args.Delaminate.Delaminates)
            return SuperMatterVisualState.Delaminate;
        if (args.Integrity < 35)
            return SuperMatterVisualState.Danger;
        if (args.Integrity < 75)
            return SuperMatterVisualState.Warning;
        if (args.IsActive)
            return SuperMatterVisualState.Okay;
        return SuperMatterVisualState.Disable;
    }
}
