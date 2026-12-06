// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Frozen;
using Content.Shared.Emag.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.SS220.MetalDetector;
using Robust.Shared.Audio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Reactions of the gate: greetings, taunts, alarm and the secret mode electrocution.
/// </summary>
public sealed partial class MetalDetectorSystem
{
    private static readonly LocId[] CentcomGreetings =
    [
        "metaldetector-job-centcom-1",
        "metaldetector-job-centcom-2",
        "metaldetector-job-centcom-3",
        "metaldetector-job-centcom-4",
        "metaldetector-job-centcom-5",
    ];

    private static readonly LocId[] CentcomContraband =
    [
        "metaldetector-contraband-centcom-1",
        "metaldetector-contraband-centcom-2",
        "metaldetector-contraband-centcom-3",
        "metaldetector-contraband-centcom-4",
        "metaldetector-contraband-centcom-5",
    ];

    private static readonly FrozenDictionary<ProtoId<JobPrototype>, LocId[]> JobGreetings =
        new Dictionary<ProtoId<JobPrototype>, LocId[]>
        {
            ["Captain"] = ["metaldetector-job-captain"],
            ["HeadOfPersonnel"] = ["metaldetector-job-hop"],
            ["ChiefEngineer"] = ["metaldetector-job-ce"],
            ["ChiefMedicalOfficer"] = ["metaldetector-job-cmo"],
            ["ResearchDirector"] = ["metaldetector-job-rd"],
            ["HeadOfSecurity"] = ["metaldetector-job-hos"],
            ["Quartermaster"] = ["metaldetector-job-qm"],
            ["Clown"] = ["metaldetector-clown-good"],
            ["NanoTrasenRepresentative"] = ["metaldetector-job-ntrep"],
            ["CentralCommandOfficial"] = CentcomGreetings,
            ["CentcomFieldOfficer"] = CentcomGreetings,
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<ProtoId<JobPrototype>, LocId[]> JobContraband =
        new Dictionary<ProtoId<JobPrototype>, LocId[]>
        {
            ["Captain"] =
            [
                "metaldetector-contraband-captain-1",
                "metaldetector-contraband-captain-2",
                "metaldetector-contraband-captain-3",
            ],
            ["NanoTrasenRepresentative"] =
            [
                "metaldetector-contraband-ntrep-1",
                "metaldetector-contraband-ntrep-2",
                "metaldetector-contraband-ntrep-3",
            ],
            ["Clown"] = ["metaldetector-clown-bad"],
            ["CentralCommandOfficial"] = CentcomContraband,
            ["CentcomFieldOfficer"] = CentcomContraband,
        }.ToFrozenDictionary();

    /// <summary>
    /// Jobs that always get their own lines: the captain and the corporate representatives.
    /// </summary>
    private static readonly FrozenSet<ProtoId<JobPrototype>> AlwaysSpecialJobs =
        new HashSet<ProtoId<JobPrototype>>
        {
            "Captain",
            "NanoTrasenRepresentative",
            "CentralCommandOfficial",
            "CentcomFieldOfficer",
        }.ToFrozenSet();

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

        PlayReaction(ent, message, ent.Comp.Beep, ent.Owner, ent.Comp.ContrabandPopup, ent.Owner,
            MetalDetectorVisualState.Alarm);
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

        PlayReaction(ent, Loc.GetString(message), ent.Comp.ShockSound, target, ent.Comp.ShockPopup, target,
            MetalDetectorVisualState.Secret);
    }

    /// <summary>
    /// Shared part of every reaction: speech, sound, popup and the temporary sprite.
    /// </summary>
    private void PlayReaction(Entity<MetalDetectorComponent> ent,
        string message,
        SoundSpecifier sound,
        EntityUid soundTarget,
        LocId popup,
        EntityUid popupTarget,
        MetalDetectorVisualState state)
    {
        DebugTools.Assert(ent.Comp.ReactionDuration >= TimeSpan.Zero);

        Say(ent, message);
        _audio.PlayPvs(sound, soundTarget);
        _popup.PopupEntity(Loc.GetString(popup), popupTarget, PopupType.MediumCaution);

        SetVisualState(ent.Owner, state);

        var resetAt = _timing.CurTime + ent.Comp.ReactionDuration;
        ent.Comp.ReactionEndsAt = resetAt;
        Timer.Spawn(ent.Comp.ReactionDuration, () => ResetReactionVisual(ent.Owner, resetAt));
    }

    /// <summary>
    /// Restores the idle sprite after a reaction, unless a newer reaction has already extended it.
    /// </summary>
    private void ResetReactionVisual(EntityUid uid, TimeSpan resetAt)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<MetalDetectorComponent>(uid, out var comp))
            return;

        if (comp.ReactionEndsAt > resetAt)
            return;

        UpdateVisualState(uid);
    }

    /// <summary>
    /// The captain and the corporate representatives always hear their own line;
    /// heads of staff and the clown only rarely, everyone else gets the common phrase.
    /// </summary>
    private string GetGreeting(EntityUid uid, MetalDetectorComponent comp)
    {
        var name = ResolveVisitorName(uid);
        return TryPickJobLine(uid, comp, JobGreetings, name) ?? Loc.GetString(comp.ClearMessage);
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
        var name = ResolveVisitorName(uid);
        return TryPickJobLine(uid, comp, JobContraband, name) ?? RandomPhrase(comp.ContrabandMessages, name);
    }

    /// <summary>
    /// Picks a job-specific line: always for the captain and corporate representatives, rarely for the rest.
    /// </summary>
    private string? TryPickJobLine(EntityUid uid,
        MetalDetectorComponent comp,
        IReadOnlyDictionary<ProtoId<JobPrototype>, LocId[]> table,
        string name)
    {
        DebugTools.Assert(comp.SpecialPhraseChance is >= 0f and <= 1f);

        if (!TryGetJob(uid, out var job))
            return null;

        if (!table.TryGetValue(job, out var lines) || lines.Length == 0)
            return null;

        if (!AlwaysSpecialJobs.Contains(job) && !_random.Prob(comp.SpecialPhraseChance))
            return null;

        return RandomPhrase(lines, name);
    }

    /// <summary>
    /// Job from the ID card: the prototype field when it is set, otherwise the localized job title.
    /// </summary>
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

    /// <summary>Full name from the ID card, falling back to the entity name.</summary>
    private string ResolveVisitorName(EntityUid uid)
    {
        if (_idCard.TryFindIdCard(uid, out var card) && !string.IsNullOrWhiteSpace(card.Comp.FullName))
            return card.Comp.FullName!;

        return Identity.Name(uid, EntityManager);
    }
}
