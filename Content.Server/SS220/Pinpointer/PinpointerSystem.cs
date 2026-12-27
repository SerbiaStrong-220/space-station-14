// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mobs.Components;
using Content.Shared.Pinpointer;
using Content.Shared.SS220.Pinpointer;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Pinpointer;

public sealed partial class PinpointerSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _uiSystem = default!;
    [Dependency] private SharedPinpointerSystem _pinpointer = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;

    // Snapshots are shared only within a refresh batch. Published sets must never be mutated.
    private readonly Dictionary<MapId, HashSet<TrackedItem>> _crewLists = [];
    private readonly Dictionary<MapId, HashSet<TrackedItem>> _itemLists = [];
    private readonly Dictionary<Type, HashSet<TrackedItem>> _componentLists = [];
    private readonly Dictionary<(MapId Map, string Dna), EntityUid?> _dnaTargets = [];
    private readonly List<EntityUid> _pendingDnaSearches = [];
    private readonly HashSet<TrackedItem> _emptyList = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PinpointerComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<PinpointerComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<PinpointerComponent, PinpointerTargetPick>(OnPickTarget);
        SubscribeLocalEvent<PinpointerComponent, PinpointerCrewTargetPick>(OnPickCrew);
        SubscribeLocalEvent<PinpointerComponent, PinpointerDnaPick>(OnDnaPicked);
        SubscribeLocalEvent<PinpointerComponent, PinpointerSelectDnaMessage>(OnSelectDna);
        SubscribeLocalEvent<PinpointerComponent, PinpointerAddDnaMessage>(OnAddDna);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _gameTiming.CurTime;
        var query = EntityQueryEnumerator<PinpointerComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uid, out var pinpointer, out var ui))
        {
            if (curTime < pinpointer.NextUpdate || !_uiSystem.HasUi(uid, PinpointerUIKey.Key, ui))
                continue;

            pinpointer.NextUpdate = curTime + pinpointer.UpdateInterval;
            if (TryGetDnaSearch((uid, pinpointer), out var key))
            {
                _pendingDnaSearches.Add(uid);
                _dnaTargets.TryAdd(key, null);
                continue;
            }

            RefreshPinpointer(uid, pinpointer, ui);
        }

        if (_pendingDnaSearches.Count != 0)
        {
            CollectDnaTargets();
            foreach (var pending in _pendingDnaSearches)
            {
                if (TerminatingOrDeleted(pending) || !TryComp<PinpointerComponent>(pending, out var pendingPinpointer) ||
                    !TryComp<UserInterfaceComponent>(pending, out var pendingUi) ||
                    !_uiSystem.HasUi(pending, PinpointerUIKey.Key, pendingUi))
                {
                    continue;
                }

                // Recheck the request before applying a result collected earlier in this batch.
                if (TryGetDnaSearch((pending, pendingPinpointer), out var pendingKey))
                {
                    if (!_dnaTargets.TryGetValue(pendingKey, out var target))
                        target = FindDnaTarget(pendingKey.Map, pendingKey.Dna);

                    SetDnaTarget((pending, pendingPinpointer), pendingKey.Dna, target);
                }

                RefreshPinpointer(pending, pendingPinpointer, pendingUi);
            }

            _pendingDnaSearches.Clear();
            _dnaTargets.Clear();
        }

        ClearSnapshots();
    }

    private bool TryGetDnaSearch(Entity<PinpointerComponent> ent, out (MapId Map, string Dna) key)
    {
        key = default;
        if (ent.Comp.Mode != PinpointerMode.Dna || !ent.Comp.IsActive ||
            ent.Comp.DnaToTrack is not { Length: > 0 } dna ||
            (ent.Comp.Target is { } target && !TerminatingOrDeleted(target)))
        {
            return false;
        }

        key = (Transform(ent).MapID, dna);
        return true;
    }

    private void RefreshPinpointer(EntityUid uid, PinpointerComponent pinpointer, UserInterfaceComponent ui)
    {
        if (pinpointer.Mode == PinpointerMode.Item && pinpointer.TrackedByDnaEntity is { } tracked && TerminatingOrDeleted(tracked))
            pinpointer.TrackedByDnaEntity = null;

        // Tracking must remain independent of UI visibility and cached UI contents.
        if (pinpointer.Target is { } selected && !IsTargetValid((uid, pinpointer), selected))
        {
            _pinpointer.SetTarget(uid, null);
            _pinpointer.SetActive(uid, false);
        }

        if (_uiSystem.IsUiOpen((uid, ui), PinpointerUIKey.Key))
            UpdateUserInterface((uid, pinpointer));
    }

    private void OnUiOpened(Entity<PinpointerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, PinpointerUIKey.Key))
            return;

        UpdateUserInterface(ent);
        ClearSnapshots();
    }

    private void OnUiClosed(Entity<PinpointerComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, PinpointerUIKey.Key) && !TerminatingOrDeleted(ent.Owner) &&
            !_uiSystem.IsUiOpen(ent.Owner, PinpointerUIKey.Key))
            _uiSystem.SetUiState(ent.Owner, PinpointerUIKey.Key, null);
    }

    /// <summary>Discard batch lookups without modifying snapshots already held by BUIs.</summary>
    private void ClearSnapshots()
    {
        _crewLists.Clear();
        _itemLists.Clear();
        _componentLists.Clear();
    }

    // Use the same eligibility conditions as the suit-sensor status path, but only read
    // the ID data needed by the pinpointer; it never displays health or department data.
    private bool TryGetCrewUser(SuitSensorComponent sensor, TransformComponent transform, out EntityUid user)
    {
        user = default;
        if (sensor.Mode != SuitSensorMode.SensorCords || sensor.User is not { } wearer ||
            transform.GridUid == null || !HasComp<MobStateComponent>(wearer))
        {
            return false;
        }

        user = wearer;
        return true;
    }

    private HashSet<TrackedItem> GetCrewList(MapId map)
    {
        if (_crewLists.TryGetValue(map, out var list))
            return list;

        list = [];
        var query = EntityQueryEnumerator<SuitSensorComponent, DeviceNetworkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sensor, out _, out var transform))
        {
            if (transform.MapID != map || !TryGetCrewUser(sensor, transform, out var user))
                continue;

            string? name = null;
            string? job = null;
            if (_idCard.TryFindIdCard(user, out var card))
            {
                name = card.Comp.FullName;
                job = card.Comp.JobIcon;
            }

            list.Add(new TrackedItem(GetNetEntity(uid), name ?? Loc.GetString("suit-sensor-component-unknown-name"), job));
        }

        _crewLists.Add(map, list);
        return list;
    }

    private HashSet<TrackedItem> GetItemList(Entity<PinpointerComponent> ent, MapId map)
    {
        if (!_itemLists.TryGetValue(map, out var list))
        {
            list = [];
            var query = EntityQueryEnumerator<TrackedItemComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var transform))
            {
                if (transform.MapID == map)
                    list.Add(new TrackedItem(GetNetEntity(uid), MetaData(uid).EntityName));
            }
            _itemLists.Add(map, list);
        }

        if (ent.Comp.DnaToTrack is not { Length: > 0 } dna ||
            ent.Comp.TrackedByDnaEntity is not { } target || TerminatingOrDeleted(target))
        {
            return list;
        }

        // The extra DNA result belongs to this particular uplink, not the shared map list.
        return new HashSet<TrackedItem>(list) { new(GetNetEntity(target), dna) };
    }

    private Type? GetTargetComponent(PinpointerComponent comp)
    {
        return comp.TargetsComponent != null && _componentFactory.TryGetRegistration(comp.TargetsComponent, out var registration)
            ? registration.Type
            : null;
    }

    private HashSet<TrackedItem> GetComponentList(PinpointerComponent comp)
    {
        if (GetTargetComponent(comp) is not { } type)
            return _emptyList;

        if (_componentLists.TryGetValue(type, out var list))
            return list;

        // Component mode deliberately includes other maps and paused entities.
        list = [];
        var query = EntityManager.AllEntityQueryEnumerator(type);
        while (query.MoveNext(out var uid, out _))
            list.Add(new TrackedItem(GetNetEntity(uid), MetaData(uid).EntityName));

        _componentLists.Add(type, list);
        return list;
    }

    private bool IsTargetValid(Entity<PinpointerComponent> ent, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return false;

        var map = Transform(ent).MapID;
        var transform = Transform(target);
        switch (ent.Comp.Mode)
        {
            case PinpointerMode.Crew:
                return !IsPaused(target) && TryComp<SuitSensorComponent>(target, out var sensor) &&
                       HasComp<DeviceNetworkComponent>(target) &&
                       transform.MapID == map && TryGetCrewUser(sensor, transform, out _);
            case PinpointerMode.Item:
                return (ent.Comp.TrackedByDnaEntity == target && !string.IsNullOrEmpty(ent.Comp.DnaToTrack)) ||
                       (!IsPaused(target) && HasComp<TrackedItemComponent>(target) && transform.MapID == map);
            case PinpointerMode.Component:
                return GetTargetComponent(ent.Comp) is { } type && HasComp(target, type);
            case PinpointerMode.Dna:
                return ent.Comp.TrackedByDnaEntity == target;
            default:
                return false;
        }
    }

    private void OnPickCrew(Entity<PinpointerComponent> ent, ref PinpointerCrewTargetPick args)
    {
        if (ent.Comp.Mode == PinpointerMode.Crew)
            TryPickTarget(ent, args.Target);
    }

    private void OnPickTarget(Entity<PinpointerComponent> ent, ref PinpointerTargetPick args)
    {
        if (ent.Comp.Mode is PinpointerMode.Item or PinpointerMode.Component)
            TryPickTarget(ent, args.Target);
    }

    private void TryPickTarget(Entity<PinpointerComponent> ent, NetEntity netTarget)
    {
        if (!TryGetEntity(netTarget, out var target) || !IsTargetValid(ent, target.Value))
            return;

        _pinpointer.SetTarget(ent.Owner, target);
        _pinpointer.SetActive(ent.Owner, true);
    }

    private void OnDnaPicked(Entity<PinpointerComponent> ent, ref PinpointerDnaPick args)
    {
        if (ent.Comp.Mode != PinpointerMode.Item || string.IsNullOrEmpty(args.Dna) ||
            FindDnaTarget(Transform(ent).MapID, args.Dna) is not { } target)
        {
            return;
        }

        SetDnaTarget(ent, args.Dna, target);
        if (!ent.Comp.SavedDnas.Contains(args.Dna))
            ent.Comp.SavedDnas.Add(args.Dna);

        if (_uiSystem.IsUiOpen(ent.Owner, PinpointerUIKey.Key))
        {
            UpdateUserInterface(ent);
            ClearSnapshots();
        }
    }

    private void UpdateUserInterface(Entity<PinpointerComponent> ent)
    {
        _uiSystem.TryGetUiState<BoundUserInterfaceState>(ent.Owner, PinpointerUIKey.Key, out var state);
        var map = Transform(ent).MapID;

        switch (ent.Comp.Mode)
        {
            case PinpointerMode.Crew:
                var crew = GetCrewList(map);
                if (state is not PinpointerCrewUIState crewState || !crewState.Sensors.SetEquals(crew))
                    _uiSystem.SetUiState(ent.Owner, PinpointerUIKey.Key, new PinpointerCrewUIState(crew));
                break;
            case PinpointerMode.Item:
                var items = GetItemList(ent, map);
                if (state is not PinpointerItemUIState itemState || !itemState.Items.SetEquals(items))
                    _uiSystem.SetUiState(ent.Owner, PinpointerUIKey.Key, new PinpointerItemUIState(items));
                break;
            case PinpointerMode.Component:
                var targets = GetComponentList(ent.Comp);
                if (state is not PinpointerComponentUIState targetState || !targetState.Targets.SetEquals(targets))
                    _uiSystem.SetUiState(ent.Owner, PinpointerUIKey.Key, new PinpointerComponentUIState(targets));
                break;
            case PinpointerMode.Dna:
                if (state is not PinpointerDnaListState dnaState || dnaState.ActiveDna != ent.Comp.DnaToTrack ||
                    !dnaState.SavedDnas.SequenceEqual(ent.Comp.SavedDnas))
                {
                    _uiSystem.SetUiState(ent.Owner, PinpointerUIKey.Key,
                        new PinpointerDnaListState(new List<string>(ent.Comp.SavedDnas), ent.Comp.DnaToTrack));
                }
                break;
        }
    }

    private void OnSelectDna(Entity<PinpointerComponent> ent, ref PinpointerSelectDnaMessage args)
    {
        if (ent.Comp.Mode != PinpointerMode.Dna || !ent.Comp.SavedDnas.Contains(args.Dna))
            return;

        SetDnaTarget(ent, args.Dna, FindDnaTarget(Transform(ent).MapID, args.Dna));
        UpdateDnaList(ent);
    }

    private void OnAddDna(Entity<PinpointerComponent> ent, ref PinpointerAddDnaMessage args)
    {
        if (ent.Comp.Mode != PinpointerMode.Dna || string.IsNullOrWhiteSpace(args.Dna))
            return;

        var cleanDna = args.Dna.ToUpper().Trim();
        if (!ent.Comp.SavedDnas.Contains(cleanDna))
            ent.Comp.SavedDnas.Add(cleanDna);

        SetDnaTarget(ent, cleanDna, FindDnaTarget(Transform(ent).MapID, cleanDna));
        UpdateDnaList(ent);
    }

    private EntityUid? FindDnaTarget(MapId map, string dna)
    {
        var query = EntityQueryEnumerator<DnaComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var transform))
        {
            if (comp.DNA == dna && transform.MapID == map)
                return uid;
        }

        return null;
    }

    /// <summary>
    /// Resolve only the requested map/DNA pairs in this batch, retaining the first match
    /// in normal entity-query order. A single distinct request keeps the early-exit search.
    /// </summary>
    private void CollectDnaTargets()
    {
        if (_dnaTargets.Count == 1)
        {
            foreach (var key in _dnaTargets.Keys)
            {
                _dnaTargets[key] = FindDnaTarget(key.Map, key.Dna);
                return;
            }
        }

        var remaining = _dnaTargets.Count;
        var query = EntityQueryEnumerator<DnaComponent, TransformComponent>();
        while (remaining > 0 && query.MoveNext(out var uid, out var comp, out var transform))
        {
            if (string.IsNullOrEmpty(comp.DNA))
                continue;

            var key = (transform.MapID, comp.DNA);
            if (!_dnaTargets.TryGetValue(key, out var target) || target != null)
                continue;

            _dnaTargets[key] = uid;
            remaining--;
        }
    }

    private void SetDnaTarget(Entity<PinpointerComponent> ent, string dna, EntityUid? target)
    {
        ent.Comp.DnaToTrack = dna;
        ent.Comp.TrackedByDnaEntity = target;
        _pinpointer.SetTarget(ent.Owner, target);
        _pinpointer.SetActive(ent.Owner, true);
    }

    private void UpdateDnaList(Entity<PinpointerComponent> ent)
    {
        if (_uiSystem.IsUiOpen(ent.Owner, PinpointerUIKey.Key))
            UpdateUserInterface(ent);
    }
}
