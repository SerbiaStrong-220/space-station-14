using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Random;
using Content.Shared.Forensics.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Paper;
using Content.Shared.Players;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.SS220.RedWings;
using Content.Shared.Station;
using Robust.Shared.Enums;
using Robust.Server.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.SS220.RedWings;

public sealed class RedWingsClientsPaperSystem : EntitySystem
{
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly SharedStationSystem _station = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;

    private bool TryGetClientList(RedWingsClientPaperComponent component, [NotNullWhen(true)] out string? redWingsClientList)
    {
        redWingsClientList = null;
        var clientAmount = component.ClientAmount;

        if (_station.GetStations().FirstOrNull() is not { } station)
            return false;

        var forbiddenDepartments = new HashSet<ProtoId<DepartmentPrototype>>(component.ForbiddenDepartment);
        var forbiddenSpeciesSet = new HashSet<ProtoId<SpeciesPrototype>>(component.ForbiddenSpecies);

        var validClients = new List<(string Name, string? Dna)>();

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

            if (!_mind.TryGetMind(entityUid, out var mindId, out var mindComp))
                continue;

            if (mindComp.UserId != session.UserId)
                continue;

            if (!_jobs.MindTryGetJob(mindId, out var job))
                continue;

            if (!_jobs.TryGetAllDepartments(job.ID, out var departments))
                continue;

            if (departments.Any(dept => forbiddenDepartments.Contains(dept.ID)))
                continue;

            if (!TryComp(entityUid, out HumanoidProfileComponent? profile))
                continue;

            if (forbiddenSpeciesSet.Contains(profile.Species))
                continue;

            var name = MetaData(entityUid).EntityName;

            string? dna = null;
            if (TryComp(entityUid, out DnaComponent? dnaComp))
                dna = dnaComp.DNA;

            validClients.Add((name, dna));
        }

        if (validClients.Count == 0)
            return false;

        _random.Shuffle(validClients);
        var selectedClients = validClients.Take(clientAmount).ToList();

        var clientMessage = new FormattedMessage();
        clientMessage.PushNewline();

        foreach (var (name, dna) in selectedClients)
        {
            var insuranceText = GetInsuranceText(component);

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
}