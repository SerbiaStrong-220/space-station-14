// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Power.Components;
using Robust.Client.GameObjects;
using Content.Shared.SS220.SuperMatter.Ui;
using Content.Client.SS220.SuperMatter.Ui;
using Robust.Shared.Timing;
using Content.Shared.SS220.SuperMatter.Observer;
using Content.Client.UserInterface.Fragments;
using Content.Client.SS220.Cartridges;
using Robust.Shared.Random;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Enums;
using Content.Shared.SS220.CCVars;

namespace Content.Client.SS220.SuperMatter.Observer;

public sealed partial class SuperMatterObserverSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _userInterface = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private IConfigurationManager _config = default!;

    // 120 like 2 minutes with update rate 1 sec
    public const int MAX_CACHED_AMOUNT = 120;

    private const float RandomEventChance = 0.02f;

    private float _updateDelay = 1f;
    private TimeSpan _nextUpdateTime;
    private static readonly SuperMatterObserverInitState EmptyInitState = new([]);
    // The value identifies the currently attached window or cartridge root.
    private readonly Dictionary<EntityUid, object> _openReceivers = [];
    private readonly List<EntityUid> _receiverSnapshot = [];
    private readonly HashSet<EntityUid> _pendingReceivers = [];
    private readonly Dictionary<EntityUid, EntityUid> _initializedReceivers = [];
    private readonly List<(EntityUid Receiver, bool Reset)> _staleReceivers = [];
    private readonly Dictionary<EntityUid, ObserverInitGroup> _initGroups = [];
    private readonly HashSet<EntityUid> _changedObserverGrids = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SuperMatterObserverReceiverComponent, ComponentShutdown>(OnReceiverShutdown);
        SubscribeLocalEvent<SuperMatterObserverComponent, ComponentStartup>(OnObserverStartup);
        SubscribeLocalEvent<SuperMatterObserverComponent, ComponentShutdown>(OnObserverShutdown);
        SubscribeLocalEvent<SuperMatterObserverComponent, EntParentChangedMessage>(OnObserverParentChanged);

        SubscribeNetworkEvent<SuperMatterStateUpdate>(OnCrystalUpdate);
        SubscribeNetworkEvent<SuperMatterStateDeleted>(OnCrystalDelete);

        Subs.CVar(_config, CCVars220.SuperMatterUpdateNetworkDelay, OnDelayChanged, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_gameTiming.CurTime <= _nextUpdateTime)
            return;

        _nextUpdateTime = _gameTiming.CurTime + TimeSpan.FromSeconds(_updateDelay);
        RefreshPendingReceivers();
    }

    /// <summary>Initializes open receiver UIs and reconciles their current observer grids.</summary>
    private void RefreshPendingReceivers()
    {
        RefreshInitializedReceivers();
        if (_pendingReceivers.Count == 0)
            return;

        try
        {
            // Group only live receivers waiting for initialization, once per grid.
            _staleReceivers.Clear();
            foreach (var receiver in _pendingReceivers)
            {
                if (!TryGetReceiverUi(receiver, out _, out _) || !TryComp(receiver, out TransformComponent? xform))
                {
                    _staleReceivers.Add((receiver, false));
                    continue;
                }
                if (xform.GridUid is not { } grid)
                    continue;

                if (!_initGroups.TryGetValue(grid, out var group))
                {
                    group = new ObserverInitGroup();
                    _initGroups.Add(grid, group);
                }
                group.Receivers.Add(receiver);
            }
            foreach (var (uid, _) in _staleReceivers)
                ForgetReceiver(uid);
            _staleReceivers.Clear();

            // The old GetChildEntities call scanned all observers for each pending receiver.
            // Preserve direct-child semantics, but collect the requested grids in one scan.
            if (_initGroups.Count > 0)
            {
                var query = AllEntityQuery<SuperMatterObserverComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var comp, out var xform))
                {
                    if (xform.GridUid is not { } grid || !_initGroups.TryGetValue(grid, out var group) ||
                        !IsObserverOnGrid(uid, xform, grid))
                    {
                        continue;
                    }
                    group.Observers.Add((uid, comp));
                    group.Powered |= IsPowered(uid);
                }
            }

            foreach (var (grid, group) in _initGroups)
            {
                // The list is an immutable snapshot for this initialization batch, never reused or mutated.
                SuperMatterObserverInitState? state = null;
                foreach (var receiver in group.Receivers)
                {
                    if (!TryGetReceiverUi(receiver, out var bui, out var fragment))
                    {
                        ForgetReceiver(receiver);
                        continue;
                    }
                    if (!group.Powered)
                    {
                        // A previously initialized receiver undergoing a topology refresh must release
                        // old observer references if its grid can no longer initialize it.
                        if (_initializedReceivers.Remove(receiver))
                            SendState(bui, fragment, EmptyInitState);
                        continue;
                    }

                    state ??= new SuperMatterObserverInitState(group.Observers);
                    SendState(bui, fragment, state);
                    _initializedReceivers[receiver] = grid;
                    _pendingReceivers.Remove(receiver);
                }
            }
        }
        finally
        {
            _initGroups.Clear();
            _staleReceivers.Clear();
        }
    }

    private void RefreshInitializedReceivers()
    {
        _staleReceivers.Clear();
        foreach (var (receiver, grid) in _initializedReceivers)
        {
            if (!TryGetReceiverUi(receiver, out _, out var fragment) || !TryComp(receiver, out TransformComponent? xform))
            {
                _staleReceivers.Add((receiver, false));
                continue;
            }
            if (xform.GridUid != grid)
            {
                _staleReceivers.Add((receiver, true));
                continue;
            }
            if (fragment is { IsInitd: false })
                _pendingReceivers.Add(receiver);
        }
        foreach (var (receiver, reset) in _staleReceivers)
        {
            ForgetReceiver(receiver);
            if (!reset)
                continue;
            _pendingReceivers.Add(receiver);
            if (TryGetReceiverUi(receiver, out var bui, out var fragment))
                SendState(bui, fragment, EmptyInitState);
        }
        _staleReceivers.Clear();
    }

    private void OnCrystalUpdate(SuperMatterStateUpdate args)
    {
        EntityUid? grid = null;
        var map = MapId.Nullspace;
        if (TryGetEntity(args.SMGridId, out var gridUid) &&
            !TerminatingOrDeleted(gridUid.Value) && TryComp(gridUid.Value, out TransformComponent? gridXform))
        {
            grid = gridUid;
            map = gridXform.MapID;
        }

        var hasObserver = false;
        var hasPoweredObserver = false;
        _changedObserverGrids.Clear();
        // Scan each observer once, including unpowered ones that cache telemetry. Remove entries
        // for this crystal from observers of its former grids if the crystal has moved.
        var observers = AllEntityQuery<SuperMatterObserverComponent, TransformComponent>();
        while (observers.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!IsLive(uid))
                continue;

            if (grid is not { } sourceGrid || map == MapId.Nullspace || xform.MapID != map || !IsObserverOnGrid(uid, xform, sourceGrid))
            {
                // An unresolved network grid or temporarily detached observer is not evidence that a
                // previously cached crystal has moved. Only discard on an authoritative change.
                if ((args.SMGridId == null || (grid != null && map != MapId.Nullspace && xform.GridUid != null && xform.GridUid != grid)) &&
                    TryDeleteData(args.Id, comp) && comp.CacheGrid is { } oldGrid)
                {
                    _changedObserverGrids.Add(oldGrid);
                }
                continue;
            }

            if (comp.CacheGrid != sourceGrid)
            {
                ClearObserverData(comp);
                comp.CacheGrid = sourceGrid;
                _changedObserverGrids.Add(sourceGrid);
            }
            hasObserver = true;
            hasPoweredObserver |= IsPowered(uid);
            if (!comp.Names.TryGetValue(args.Id, out var previousName) || previousName != args.Name)
                _changedObserverGrids.Add(sourceGrid);
            CacheSample(comp, args);
        }
        foreach (var changedGrid in _changedObserverGrids)
            QueueGridRefresh(changedGrid);
        _changedObserverGrids.Clear();

        if (!hasObserver || grid is not { } visualGrid)
            return;

        var visualState = GetVisualState(args);
        if (_robustRandom.Prob(RandomEventChance))
            visualState = SuperMatterVisualState.RandomEvent;
        TryGetEntity(args.CrystalEntity, out var crystal);
        // The visual receivers are enumerated once, and no references survive the event.
        var visuals = AllEntityQuery<SuperMatterObserverVisualReceiverComponent, TransformComponent>();
        while (visuals.MoveNext(out var uid, out var receiver, out var xform))
        {
            if (xform.ParentUid != visualGrid || xform.GridUid != visualGrid || xform.MapID != map ||
                !IsLive(uid) || (receiver.CrystalOnly && uid != crystal) || !TryComp<AppearanceComponent>(uid, out var appearance))
            {
                continue;
            }

            // Physical crystals receive only their own sample. Unbound screens retain the existing grid stream.
            _appearanceSystem.SetData(uid, SuperMatterVisuals.VisualState, visualState, appearance);
        }

        if (!hasPoweredObserver || _openReceivers.Count == 0)
            return;

        // The receiver scope remains the map. One powered observer is sufficient, and each live UI
        // receives the sample once regardless of how many observers are on the crystal's grid.
        SuperMatterObserverUpdateState? state = null;
        _receiverSnapshot.Clear();
        _receiverSnapshot.AddRange(_openReceivers.Keys);
        try
        {
            foreach (var uid in _receiverSnapshot)
            {
                if (!TryComp<TransformComponent>(uid, out var xform) || xform.MapID != map)
                    continue;

                if (!TryGetReceiverUi(uid, out var bui, out var fragment))
                    continue;

                if (!_initializedReceivers.ContainsKey(uid) || fragment is { IsInitd: false })
                {
                    _pendingReceivers.Add(uid);
                    continue;
                }

                state ??= new SuperMatterObserverUpdateState(args.Id, args.Name, _updateDelay, args.Integrity,
                    args.Pressure, args.Temperature, args.Matter, args.InternalEnergy, args.GasRatios, args.TotalMoles, args.Delaminate);
                SendState(bui, fragment, state);
            }
        }
        finally
        {
            _receiverSnapshot.Clear();
        }
    }

    private void CacheSample(SuperMatterObserverComponent comp, SuperMatterStateUpdate args)
    {
        comp.Names[args.Id] = args.Name;
        comp.DelaminationStatuses[args.Id] = args.Delaminate;
        if (!comp.Integrities.ContainsKey(args.Id))
        {
            comp.Integrities[args.Id] = new();
            comp.Pressures[args.Id] = new();
            comp.Temperatures[args.Id] = new();
            comp.Matters[args.Id] = new();
            comp.InternalEnergy[args.Id] = new();
        }
        AddToCacheList(comp.Integrities[args.Id], args.Integrity);
        AddToCacheList(comp.Pressures[args.Id], args.Pressure);
        AddToCacheList(comp.Temperatures[args.Id], args.Temperature);
        AddToCacheList(comp.Matters[args.Id], args.Matter);
        AddToCacheList(comp.InternalEnergy[args.Id], args.InternalEnergy);
    }

    private void OnCrystalDelete(SuperMatterStateDeleted args)
    {
        _changedObserverGrids.Clear();
        var query = AllEntityQuery<SuperMatterObserverComponent, TransformComponent>();
        while (query.MoveNext(out _, out var comp, out var xform))
        {
            if (TryDeleteData(args.ID, comp) && xform.GridUid is { } grid)
                _changedObserverGrids.Add(grid);
        }
        foreach (var grid in _changedObserverGrids)
            QueueGridRefresh(grid);
        _changedObserverGrids.Clear();
    }

    private void OnDelayChanged(float delay)
    {
        _updateDelay = delay;
    }

    internal void RegisterReceiver(EntityUid uid, object view)
    {
        if (TerminatingOrDeleted(uid) || !HasComp<SuperMatterObserverReceiverComponent>(uid))
            return;

        if (_openReceivers.TryGetValue(uid, out var current) && ReferenceEquals(current, view))
            return;

        _openReceivers[uid] = view;
        ForgetReceiver(uid);
        _pendingReceivers.Add(uid);
    }

    internal void UnregisterReceiver(EntityUid uid, object view)
    {
        if (!_openReceivers.TryGetValue(uid, out var current) || !ReferenceEquals(current, view))
            return;

        _openReceivers.Remove(uid);
        ForgetReceiver(uid);
    }

    private void OnReceiverShutdown(Entity<SuperMatterObserverReceiverComponent> ent, ref ComponentShutdown args)
    {
        _openReceivers.Remove(ent.Owner);
        ForgetReceiver(ent.Owner);
    }

    private void ForgetReceiver(EntityUid uid)
    {
        _pendingReceivers.Remove(uid);
        _initializedReceivers.Remove(uid);
    }

    private void QueueGridRefresh(EntityUid? grid)
    {
        if (grid == null)
            return;

        foreach (var (receiver, initializedGrid) in _initializedReceivers)
        {
            if (initializedGrid == grid)
                _pendingReceivers.Add(receiver);
        }
    }

    private void OnObserverStartup(Entity<SuperMatterObserverComponent> ent, ref ComponentStartup args)
    {
        if (TryComp(ent.Owner, out TransformComponent? xform))
            QueueGridRefresh(xform.GridUid);
    }

    private void OnObserverShutdown(Entity<SuperMatterObserverComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp(ent.Owner, out TransformComponent? xform))
            QueueGridRefresh(xform.GridUid);
        ClearObserverData(ent.Comp);
    }

    private void OnObserverParentChanged(Entity<SuperMatterObserverComponent> ent, ref EntParentChangedMessage args)
    {
        if (args.OldParent == args.Transform.ParentUid)
            return;
        QueueGridRefresh(args.OldParent);
        if (!IsLive(ent.Owner))
            return;

        var grid = args.Transform.GridUid;
        if (ent.Comp.CacheGrid != grid)
        {
            QueueGridRefresh(ent.Comp.CacheGrid);
            ClearObserverData(ent.Comp);
            ent.Comp.CacheGrid = grid;
        }
        QueueGridRefresh(grid);
    }

    private bool IsLive(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && (MetaData(uid).Flags & MetaDataFlags.Detached) == 0;
    }

    private bool IsObserverOnGrid(EntityUid uid, TransformComponent xform, EntityUid grid)
    {
        return xform.ParentUid == grid && xform.GridUid == grid && IsLive(uid);
    }

    private bool IsPowered(EntityUid uid)
    {
        return TryComp<ApcPowerReceiverComponent>(uid, out var power) && power.Powered;
    }

    private static void AddToCacheList<T>(List<T> list, T value)
    {
        if (list.Count == MAX_CACHED_AMOUNT)
            list.RemoveAt(0);
        list.Add(value);
    }

    private static bool TryDeleteData(int id, SuperMatterObserverComponent comp)
    {
        var removed = comp.Names.Remove(id);
        comp.Integrities.Remove(id);
        comp.Pressures.Remove(id);
        comp.Temperatures.Remove(id);
        comp.Matters.Remove(id);
        comp.InternalEnergy.Remove(id);
        comp.DelaminationStatuses.Remove(id);
        return removed;
    }

    private static void ClearObserverData(SuperMatterObserverComponent comp)
    {
        comp.Names.Clear();
        comp.Integrities.Clear();
        comp.Pressures.Clear();
        comp.Temperatures.Clear();
        comp.Matters.Clear();
        comp.InternalEnergy.Clear();
        comp.DelaminationStatuses.Clear();
    }

    private bool TryGetReceiverUi(EntityUid uid, out SuperMatterObserverBUI? bui, out SupermatterObserverUi? fragment)
    {
        bui = null;
        fragment = null;
        if (!IsLive(uid) || !HasComp<SuperMatterObserverReceiverComponent>(uid))
            return false;

        if (_userInterface.TryGetOpenUi(uid, SuperMatterObserverUiKey.Key, out var openUi) && openUi is SuperMatterObserverBUI observerBui)
        {
            bui = observerBui;
            return true;
        }
        if (TryComp<UIFragmentComponent>(uid, out var uiFragment) && uiFragment.Ui is SupermatterObserverUi { IsOpen: true } observerFragment)
        {
            fragment = observerFragment;
            return true;
        }
        return false;
    }

    private static void SendState(SuperMatterObserverBUI? bui, SupermatterObserverUi? fragment, BoundUserInterfaceState state)
    {
        if (bui != null)
            bui.DirectUpdateState(state);
        else
            fragment?.UpdateState(state);
    }

    public override void Shutdown()
    {
        _openReceivers.Clear();
        _receiverSnapshot.Clear();
        _pendingReceivers.Clear();
        _initializedReceivers.Clear();
        _initGroups.Clear();
        _staleReceivers.Clear();
        _changedObserverGrids.Clear();
        base.Shutdown();
    }

    private sealed class ObserverInitGroup
    {
        public readonly List<EntityUid> Receivers = [];
        public readonly List<Entity<SuperMatterObserverComponent>> Observers = [];
        public bool Powered;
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
