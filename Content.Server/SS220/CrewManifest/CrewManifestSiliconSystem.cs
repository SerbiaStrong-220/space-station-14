// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Silicons.Borgs;
using Content.Server.Silicons.StationAi;
using Content.Server.Station.Systems;
using Content.Shared.SS220.CrewManifest;
using Content.Shared.GameTicking;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.CrewManifest;

/// <summary>
///     Collects the synthetics (borgs and station AIs) displayed in the crew manifest.
/// </summary>
public sealed partial class CrewManifestSiliconSystem : EntitySystem
{
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
        SubscribeLocalEvent<StationAiCoreComponent, SiliconManifestCoreChangedEvent>(OnAiCoreChanged);
        SubscribeLocalEvent<StationAiHeldComponent, EntityTerminatingEvent>(OnAiTerminating);
        SubscribeLocalEvent<EntityRenamedEvent>(OnEntityRenamed);
        SubscribeLocalEvent<SiliconManifestMemberComponent, EntityTerminatingEvent>(OnBorgTerminating);
    }

    public bool IsRegistered(EntityUid borg, EntityUid station)
    {
        return TryComp<SiliconManifestMemberComponent>(borg, out var member) && member.Station == station;
    }

    /// <summary>
    ///     Sets whether a borg is listed in a station's manifest.
    /// </summary>
    public void SetMember(EntityUid borg, EntityUid station, bool inManifest)
    {
        if (inManifest)
        {
            if (IsRegistered(borg, station))
                return;

            var newMember = EnsureComp<SiliconManifestMemberComponent>(borg);
            newMember.Station = station;
            RaiseManifestChanged(station);
            return;
        }

        if (!TryComp<SiliconManifestMemberComponent>(borg, out var member) || member.Station != station)
            return;

        RemComp<SiliconManifestMemberComponent>(borg);
        RaiseManifestChanged(station);
    }

    /// <summary>
    ///     Rebuilds the manifest of the station the borg is listed in.
    /// </summary>
    public void NotifyChanged(EntityUid borg)
    {
        if (!TryComp<SiliconManifestMemberComponent>(borg, out var member) || member.Station == EntityUid.Invalid)
            return;

        RaiseManifestChanged(member.Station);
    }

    private void RaiseManifestChanged(EntityUid station)
    {
        var ev = new SiliconManifestChangedEvent(station);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    ///     Builds the synthetic entries for a station's manifest.
    /// </summary>
    public SyntheticManifestEntry[] BuildSynthetics(EntityUid station)
    {
        var entries = new List<SyntheticManifestEntry>();

        var coreQuery = EntityQueryEnumerator<StationAiCoreComponent, StationAiHolderComponent>();
        while (coreQuery.MoveNext(out var coreUid, out _, out var holder))
        {
            if (_station.GetOwningStation(coreUid) != station)
                continue;

            if (!_stationAi.TryGetHeld((coreUid, (StationAiHolderComponent?)holder), out var aiUid) ||
                TerminatingOrDeleted(aiUid.Value))
            {
                continue;
            }

            entries.Add(new SyntheticManifestEntry(
                MetaData(aiUid.Value).EntityName,
                chassisName: null,
                jobIcon: _prototype.Index(StationAiSystem.StationAiJobId).Icon));
        }

        var borgs = new List<SyntheticManifestEntry>();
        var borgQuery = EntityQueryEnumerator<SiliconManifestMemberComponent>();
        while (borgQuery.MoveNext(out var borgUid, out var member))
        {
            if (member.Station != station || TerminatingOrDeleted(borgUid))
                continue;

            borgs.Add(new SyntheticManifestEntry(
                MetaData(borgUid).EntityName,
                GetBorgChassisName(borgUid),
                GetBorgJobIcon(borgUid)));
        }

        borgs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        entries.AddRange(borgs);

        return entries.ToArray();
    }

    private string GetBorgChassisName(EntityUid borg)
    {
        if (TryComp<BorgSwitchableTypeComponent>(borg, out var switchable))
        {
            if (switchable.SelectedBorgType is not { } borgTypeId ||
                !_prototype.TryIndex(borgTypeId, out BorgTypePrototype? borgType))
            {
                return Loc.GetString("silicon-manifest-chassis-none");
            }

            if (!string.IsNullOrEmpty(borgType.Name))
                return Loc.GetString(borgType.Name);
        }

        if (TryComp<BorgTransponderComponent>(borg, out var transponder) &&
            !string.IsNullOrEmpty(transponder.Name))
        {
            return transponder.Name;
        }

        return Loc.GetString("borg-type-prototype-generic");
    }

    private ProtoId<JobIconPrototype>? GetBorgJobIcon(EntityUid borg)
    {
        if (TryComp<JobStatusComponent>(borg, out var jobStatus))
            return jobStatus.JobStatusIcon;

        return null;
    }

    private void OnPlayerSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId != BorgSystem.BorgJobId.Id ||
            ev.Station == EntityUid.Invalid)
        {
            return;
        }

        var member = EnsureComp<SiliconManifestMemberComponent>(ev.Mob);
        member.Station = ev.Station;
        RaiseManifestChanged(ev.Station);
    }

    private void OnAiCoreChanged(Entity<StationAiCoreComponent> ent, ref SiliconManifestCoreChangedEvent args)
    {
        if (_station.GetOwningStation(ent.Owner) is { } station)
            RaiseManifestChanged(station);
    }

    private void OnAiTerminating(Entity<StationAiHeldComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_stationAi.TryGetCore(ent.Owner, out var core) ||
            _station.GetOwningStation(core.Owner) is not { } station ||
            TerminatingOrDeleted(station))
        {
            return;
        }

        RaiseManifestChanged(station);
    }

    private void OnBorgTerminating(Entity<SiliconManifestMemberComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Station == EntityUid.Invalid || TerminatingOrDeleted(ent.Comp.Station))
            return;

        RaiseManifestChanged(ent.Comp.Station);
    }

    private void OnEntityRenamed(ref EntityRenamedEvent args)
    {
        if (TryComp<SiliconManifestMemberComponent>(args.Uid, out var member))
        {
            if (member.Station != EntityUid.Invalid)
                RaiseManifestChanged(member.Station);

            return;
        }

        if (!HasComp<StationAiHeldComponent>(args.Uid))
            return;

        if (_station.GetOwningStation(args.Uid) is { } station)
            RaiseManifestChanged(station);
    }
}

