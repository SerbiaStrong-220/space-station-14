// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Emag.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.SS220.MetalDetector;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Reactions of the gate: greetings, taunts, alarm and the secret mode electrocution.
/// </summary>
public sealed partial class MetalDetectorSystem
{
    private static readonly EntProtoId ClownIdCardProto = "ClownIDCard";

    private static readonly LocId[] CentcomGreetings =
    {
        "metaldetector-job-centcom-1",
        "metaldetector-job-centcom-2",
        "metaldetector-job-centcom-3",
        "metaldetector-job-centcom-4",
        "metaldetector-job-centcom-5",
    };

    private static readonly LocId[] CentcomContraband =
    {
        "metaldetector-contraband-centcom-1",
        "metaldetector-contraband-centcom-2",
        "metaldetector-contraband-centcom-3",
        "metaldetector-contraband-centcom-4",
        "metaldetector-contraband-centcom-5",
    };

    private static readonly Dictionary<ProtoId<JobPrototype>, LocId[]> JobGreetings = new()
    {
        ["Captain"] = new LocId[] { "metaldetector-job-captain" },
        ["HeadOfPersonnel"] = new LocId[] { "metaldetector-job-hop" },
        ["ChiefEngineer"] = new LocId[] { "metaldetector-job-ce" },
        ["ChiefMedicalOfficer"] = new LocId[] { "metaldetector-job-cmo" },
        ["ResearchDirector"] = new LocId[] { "metaldetector-job-rd" },
        ["HeadOfSecurity"] = new LocId[] { "metaldetector-job-hos" },
        ["Quartermaster"] = new LocId[] { "metaldetector-job-qm" },
        ["NanoTrasenRepresentative"] = new LocId[] { "metaldetector-job-ntrep" },
        ["CentralCommandOfficial"] = CentcomGreetings,
        ["CentcomFieldOfficer"] = CentcomGreetings,
    };

    private static readonly Dictionary<ProtoId<JobPrototype>, LocId[]> JobContraband = new()
    {
        ["Captain"] = new LocId[]
        {
            "metaldetector-contraband-captain-1",
            "metaldetector-contraband-captain-2",
            "metaldetector-contraband-captain-3",
        },
        ["NanoTrasenRepresentative"] = new LocId[]
        {
            "metaldetector-contraband-ntrep-1",
            "metaldetector-contraband-ntrep-2",
            "metaldetector-contraband-ntrep-3",
        },
        ["CentralCommandOfficial"] = CentcomContraband,
        ["CentcomFieldOfficer"] = CentcomContraband,
    };

    /// <summary>
    /// Jobs that always get their own lines: the captain and the corporate representatives.
    /// </summary>
    private static readonly HashSet<ProtoId<JobPrototype>> AlwaysSpecialJobs = new()
    {
        "Captain",
        "NanoTrasenRepresentative",
        "CentralCommandOfficial",
        "CentcomFieldOfficer",
    };

    private void InitializeResponses()
    {
        SubscribeLocalEvent<MetalDetectorComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    private void OnGotEmagged(Entity<MetalDetectorComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Mode == MetalDetectorMode.Secret)
            return;

        ent.Comp.Mode = MetalDetectorMode.Secret;
        args.Handled = true;
    }

    private void Alarm(Entity<MetalDetectorComponent> ent, TimeSpan now, string message)
    {
        if (!TryStartCooldown(ent, now))
            return;

        Say(ent, Loc.GetString(message));
        _audio.PlayPvs(ent.Comp.Beep, ent.Owner);
        _popup.PopupEntity(Loc.GetString(ent.Comp.ContrabandPopup), ent.Owner, PopupType.MediumCaution);

        SetVisualState(ent.Owner, MetalDetectorVisualState.Alarm);
        Timer.Spawn(ent.Comp.AlarmDuration, () => ResetVisualState(ent.Owner));
    }

    /// <summary>
    /// Secret mode: electrocutes a visitor who looks too clean.
    /// </summary>
    private void Punish(Entity<MetalDetectorComponent> ent, TimeSpan now, EntityUid target)
    {
        if (!TryStartCooldown(ent, now))
            return;

        // Insulation does not help: the gate shocks regardless of gloves or hardsuit.
        // If the electrocution failed, show no message, flash or sound.
        if (!_electrocution.TryDoElectrocution(target, ent.Owner, ent.Comp.ShockDamage,
                ent.Comp.ShockDuration, true, ent.Comp.ShockSiemens, ignoreInsulation: true))
            return;

        var message = ent.Comp.SecretMessages.Length > 0
            ? ent.Comp.SecretMessages[_random.Next(ent.Comp.SecretMessages.Length)]
            : ent.Comp.ClearMessage;

        Say(ent, Loc.GetString(message));
        _audio.PlayPvs(ent.Comp.ShockSound, target);
        _popup.PopupEntity(Loc.GetString(ent.Comp.ShockPopup), target, PopupType.MediumCaution);

        SetVisualState(ent.Owner, MetalDetectorVisualState.Secret);
        Timer.Spawn(ent.Comp.AlarmDuration, () => ResetVisualState(ent.Owner));
    }

    private bool HasClownId(EntityUid uid)
    {
        return _idCard.TryFindIdCard(uid, out var card)
               && MetaData(card.Owner).EntityPrototype?.ID == ClownIdCardProto.Id;
    }

    /// <summary>
    /// The captain and the corporate representatives always hear their own line;
    /// heads of staff and the clown only rarely, everyone else gets the common phrase.
    /// </summary>
    private string GetGreeting(EntityUid uid, MetalDetectorComponent comp)
    {
        var named = TryGetJob(uid, out var job);
        var name = GetIdName(uid);

        if (named && AlwaysSpecialJobs.Contains(job) && JobGreetings.TryGetValue(job, out var always))
            return RandomPhrase(always, name);

        if (_random.Prob(comp.SpecialPhraseChance))
        {
            if (named && JobGreetings.TryGetValue(job, out var rare))
                return RandomPhrase(rare, name);

            if (HasClownId(uid))
                return Loc.GetString(comp.ClownGoodMessage);
        }

        return Loc.GetString(comp.ClearMessage);
    }

    /// <summary>
    /// Personal remark for the named visitor; returns null when it is someone else or the roll fails.
    /// </summary>
    private string? GetTaunt(EntityUid uid, MetalDetectorComponent comp)
    {
        if (string.IsNullOrEmpty(comp.TauntName) || comp.TauntMessages.Length == 0)
            return null;

        if (!string.Equals(Identity.Name(uid, EntityManager), comp.TauntName, StringComparison.OrdinalIgnoreCase))
            return null;

        if (!_random.Prob(comp.SpecialPhraseChance))
            return null;

        return RandomPhrase(comp.TauntMessages);
    }

    /// <summary>
    /// Contraband message: the captain and the corporate representatives always have their own sets,
    /// the clown rarely does, everyone else gets the default set.
    /// </summary>
    private string GetContrabandMessage(EntityUid uid, MetalDetectorComponent comp)
    {
        var named = TryGetJob(uid, out var job);
        var name = GetIdName(uid);

        if (named && AlwaysSpecialJobs.Contains(job) && JobContraband.TryGetValue(job, out var always))
            return RandomPhrase(always, name);

        if (_random.Prob(comp.SpecialPhraseChance))
        {
            if (named && JobContraband.TryGetValue(job, out var rare))
                return RandomPhrase(rare, name);

            if (HasClownId(uid))
                return Loc.GetString(comp.ClownBadMessage);
        }

        return RandomPhrase(comp.ContrabandMessages, name);
    }

    private bool TryGetJob(EntityUid uid, out ProtoId<JobPrototype> job)
    {
        job = default;

        if (!_idCard.TryFindIdCard(uid, out var card))
            return false;

        if (card.Comp.JobPrototype is { } prototype && !string.IsNullOrEmpty(prototype.Id))
        {
            job = prototype;
            return true;
        }

        // Preset ID cards (captain, heads, CentCom) do not set JobPrototype, so match by job title.
        var title = card.Comp.LocalizedJobTitle;
        if (string.IsNullOrWhiteSpace(title))
            return false;

        foreach (var id in JobGreetings.Keys)
        {
            if (!_prototypes.TryIndex(id, out var jobProto))
                continue;

            if (!string.Equals(jobProto.LocalizedName, title, StringComparison.OrdinalIgnoreCase))
                continue;

            job = id;
            return true;
        }

        return false;
    }

    private string GetIdName(EntityUid uid)
    {
        if (_idCard.TryFindIdCard(uid, out var card) && !string.IsNullOrWhiteSpace(card.Comp.FullName))
            return card.Comp.FullName!;

        return Identity.Name(uid, EntityManager);
    }
}
