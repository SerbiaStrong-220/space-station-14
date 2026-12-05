using Content.Shared.Paper;
using Robust.Shared.Random;
using Content.Server.StationRecords.Systems;
using Content.Shared.StationRecords;
using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Utility;
using Content.Shared.Station;
using System.Linq;
using Robust.Shared.Prototypes;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Mind;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Content.Shared.Ghost;
using Content.Shared.Forensics.Components;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.SS220.RedWings;
using Content.Shared.Random;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Access.Systems;

namespace Content.Server.SS220.RedWings;

public sealed partial class RedWingsClientPaperSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private StationRecordsSystem _stationRecords = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RedWingsClientPaperComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(EntityUid uid, RedWingsClientPaperComponent component, MapInitEvent args)
    {
        SetupPaper(uid, component);
    }

    private void SetupPaper(EntityUid uid, RedWingsClientPaperComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        if (!TryComp(uid, out PaperComponent? paperComp))
            return;

        if (!TryGetClientList(component, out var paperContent))
            return;

        _paper.SetContent((uid, paperComp), paperContent);
    }

    private InsuranceTier? GetRandomInsuranceTier(ProtoId<WeightedRandomPrototype> weightedRandomId)
    {
        var weightedRandom = _prototypeManager.Index(weightedRandomId);
        var weights = weightedRandom.Weights;

        if (weights.Count == 0)
            return null;

        var totalWeight = weights.Values.Sum();
        if (totalWeight <= 0)
            return null;

        var roll = _random.NextFloat() * totalWeight;
        var cumulativeWeight = 0f;

        foreach (var (id, weight) in weights)
        {
            cumulativeWeight += weight;
            if (roll > cumulativeWeight)
                continue;

            if (_prototypeManager.TryIndex<InsuranceTier>(id, out var tier))
                return tier;
        }

        foreach (var id in weights.Keys)
        {
            if (_prototypeManager.TryIndex<InsuranceTier>(id, out var tier))
                return tier;
        }

        return null;
    }

    private string GetInsuranceText(RedWingsClientPaperComponent component)
    {
        var activeTier = GetRandomInsuranceTier(component.InsuranceTiers);
        if (activeTier == null)
            return string.Empty;

        var checkedMark = Loc.GetString("redwings-checkbox-checked");
        var uncheckedMark = Loc.GetString("redwings-checkbox-unchecked");
        var activeId = activeTier.ID;

        var weightedRandom = _prototypeManager.Index(component.InsuranceTiers);

        var parts = weightedRandom.Weights.Keys
            .Select(id => _prototypeManager.Index<InsuranceTier>(id))
            .Select(tier =>
            {
                var checkbox = tier.ID == activeId ? checkedMark : uncheckedMark;
                return $"{checkbox} {Loc.GetString(tier.NameKey)}";
            });

        return string.Join(" ", parts);
    }

    private bool TryGetClientList(RedWingsClientPaperComponent component, [NotNullWhen(true)] out string? redWingsClientList)
    {
        redWingsClientList = null;
        var clientAmount = component.ClientAmount;

        var forbiddenJobIds = new HashSet<ProtoId<JobPrototype>>();
        foreach (var deptId in component.ForbiddenDepartment)
        {
            if (!_prototypeManager.TryIndex<DepartmentPrototype>(deptId, out var dept))
                continue;

            foreach (var jobId in dept.Roles)
            {
                forbiddenJobIds.Add(new ProtoId<JobPrototype>(jobId));
            }
        }

        var forbiddenSpeciesSet = new HashSet<ProtoId<SpeciesPrototype>>(component.ForbiddenSpecies);

        var validClients = new List<(string Name, string? Dna, string InsuranceText)>();

        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
            continue;

            if (session.AttachedEntity is not { } entityUid)
                continue;

            if (HasComp<GhostComponent>(entityUid))
                continue;

            if (HasComp<CryostorageContainedComponent>(entityUid))
                continue;

            if (!_mind.TryGetMind(entityUid, out var mindEntity, out var mindComp))
                continue;

            if (mindComp.UserId != session.UserId)
                continue;

            if (!_jobs.MindTryGetJob(mindEntity, out var job))
                continue;

            if (forbiddenJobIds.Contains(job.ID))
                continue;

            if (!TryComp<HumanoidProfileComponent>(entityUid, out var profile))
                continue;

            if (forbiddenSpeciesSet.Contains(profile.Species))
                continue;

            var name = MetaData(entityUid).EntityName;

            string? dna = null;
            if (TryComp<DnaComponent>(entityUid, out var dnaComp))
                dna = dnaComp.DNA;

            var insuranceText = GetInsuranceText(component);
            validClients.Add((name, dna, insuranceText));
        }

        if (validClients.Count == 0)
            return false;

        _random.Shuffle(validClients);
        var selectedClients = validClients.Take(clientAmount).ToList();

        var clientMessage = new FormattedMessage();
        clientMessage.PushNewline();

        foreach (var (name, dna, insuranceText) in selectedClients)
        {
            clientMessage.PushNewline();
            clientMessage.AddMarkupPermissive(Loc.GetString("book-text-redwings-client-middle",
                ("dna", dna ?? ""),
                ("name", name),
                ("insurance", insuranceText)));
            clientMessage.PushNewline();
        }

        clientMessage.PushNewline();

        redWingsClientList = Loc.GetString("book-text-redwings-client-start") + clientMessage + Loc.GetString("book-text-redwings-client-end");

        return true;
    }
}