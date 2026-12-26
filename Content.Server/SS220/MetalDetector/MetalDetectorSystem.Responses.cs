// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Access.Components;
using Content.Shared.Access.Components;
using Content.Shared.Contraband;
using Content.Shared.Dataset;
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
    private void InitializeResponses()
    {
        SubscribeLocalEvent<MetalDetectorComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    private void OnGotEmagged(Entity<MetalDetectorComponent> ent, ref GotEmaggedEvent args)
    {
        // Only interaction EMAGs may reprogram the gate; access EMAGs are none of its business.
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        // The EMAG is already spent on this gate: do not charge for a second use.
        if (_emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        if (ent.Comp.Mode == MetalDetectorMode.Secret)
            return;

        ent.Comp.Mode = MetalDetectorMode.Secret;
        args.Handled = true;
    }

    private void Alarm(Entity<MetalDetectorComponent> ent, TimeSpan now, string message)
    {
        if (!TryStartFeedback(ent, now))
            return;

        PlayReaction(ent, message, ent.Comp.Beep, ent.Owner, ent.Comp.ContrabandPopup, ent.Owner,
            MetalDetectorVisualState.Alarm, feedback: true);
    }

    /// <summary>
    /// Secret mode: electrocutes a visitor who looks too clean.
    /// The shock itself is never skipped by the feedback cooldown; only its sound, popup and sprite are.
    /// </summary>
    private void Punish(Entity<MetalDetectorComponent> ent, TimeSpan now, EntityUid target)
    {
        DebugTools.Assert(ent.Comp.ShockDamage > 0);
        DebugTools.Assert(ent.Comp.ShockSiemens > 0f);

        // Insulation does not help: the gate shocks regardless of gloves or hardsuit.
        // If the electrocution failed, show no message, flash or sound and do not start the cooldown.
        if (!_electrocution.TryDoElectrocution(target, ent.Owner, ent.Comp.ShockDamage,
                ent.Comp.ShockDuration, true, ent.Comp.ShockSiemens, ignoreInsulation: true))
            return;

        var feedback = TryStartFeedback(ent, now);
        var message = RandomPhrase(ent.Comp.SecretMessages);
        if (string.IsNullOrEmpty(message))
            message = Loc.GetString(ent.Comp.ClearMessage);

        PlayReaction(ent, message, ent.Comp.ShockSound, target, ent.Comp.ShockPopup, target,
            MetalDetectorVisualState.Secret, feedback);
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
        MetalDetectorVisualState state,
        bool feedback)
    {
        Say(ent, message);

        if (feedback)
        {
            _audio.PlayPvs(sound, soundTarget);
            _popup.PopupEntity(Loc.GetString(popup), popupTarget, PopupType.MediumCaution);
        }

        SetVisualState(ent.Owner, state);

        ent.Comp.ReactionEndsAt = _timing.CurTime + ent.Comp.ReactionDuration;
        EnsureComp<MetalDetectorPendingVisualComponent>(ent.Owner);
    }

    /// <summary>
    /// The captain and the corporate representatives always hear their own line;
    /// heads of staff and the clown only rarely, everyone else gets the common phrase.
    /// </summary>
    private string GetGreeting(EntityUid uid, MetalDetectorComponent comp)
    {
        var card = _idCard.TryFindIdCard(uid, out var found) ? found : (Entity<IdCardComponent>?) null;
        var name = ResolveVisitorName(uid, card);

        var line = card is { } idCard
            ? TryPickJobLine(idCard, comp, comp.JobGreetings, name)
            : null;

        return line ?? Loc.GetString(comp.ClearMessage);
    }

    /// <summary>
    /// Personal remark for the named visitor; returns null when it is someone else or the roll fails.
    /// </summary>
    private string? GetTaunt(EntityUid uid, MetalDetectorComponent comp)
    {
        if (string.IsNullOrEmpty(comp.TauntName)
            || comp.TauntMessages is not { } dataset
            || string.IsNullOrEmpty(dataset.Id))
            return null;

        if (!string.Equals(Identity.Name(uid, EntityManager), comp.TauntName, StringComparison.OrdinalIgnoreCase))
            return null;

        if (!_random.Prob(comp.SpecialPhraseChance))
            return null;

        return RandomPhrase(dataset);
    }

    /// <summary>
    /// Contraband message: the captain and the corporate representatives always have their own sets,
    /// the clown rarely does, everyone else gets the default set.
    /// </summary>
    private string GetContrabandMessage(EntityUid uid, MetalDetectorComponent comp)
    {
        var card = _idCard.TryFindIdCard(uid, out var found) ? found : (Entity<IdCardComponent>?) null;
        var name = ResolveVisitorName(uid, card);

        var line = card is { } idCard
            ? TryPickJobLine(idCard, comp, comp.JobContraband, name)
            : null;

        return line ?? RandomPhrase(comp.ContrabandMessages, name);
    }

    /// <summary>
    /// Picks a job-specific line: always for the captain and corporate representatives, rarely for the rest.
    /// </summary>
    private string? TryPickJobLine(Entity<IdCardComponent> card,
        MetalDetectorComponent comp,
        IReadOnlyDictionary<ProtoId<JobPrototype>, ProtoId<LocalizedDatasetPrototype>> table,
        string name)
    {
        DebugTools.Assert(comp.SpecialPhraseChance is >= 0f and <= 1f);

        if (!TryGetJob(card, table, out var job))
            return null;

        if (!table.TryGetValue(job, out var dataset) || string.IsNullOrEmpty(dataset.Id))
            return null;

        if (!comp.AlwaysSpecialJobs.Contains(job) && !_random.Prob(comp.SpecialPhraseChance))
            return null;

        return RandomPhrase(dataset, name);
    }

    /// <summary>
    /// Job from the ID card: the prototype field when it is set, then the preset job, otherwise the localized title.
    /// </summary>
    private bool TryGetJob(Entity<IdCardComponent> card,
        IReadOnlyDictionary<ProtoId<JobPrototype>, ProtoId<LocalizedDatasetPrototype>> table,
        out ProtoId<JobPrototype> job)
    {
        if (TryGetCardJob(card, out job))
            return true;

        var title = card.Comp.LocalizedJobTitle;
        if (string.IsNullOrWhiteSpace(title))
            return false;

        foreach (var id in table.Keys)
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

    /// <summary>
    /// Job stored on the card itself or on the preset component; localized titles are resolved by the caller.
    /// </summary>
    private bool TryGetCardJob(Entity<IdCardComponent> card, out ProtoId<JobPrototype> job)
    {
        if (card.Comp.JobPrototype is { } prototype && !string.IsNullOrEmpty(prototype.Id))
        {
            job = prototype;
            return true;
        }

        // Preset ID cards (captain, heads, CentCom) set the job on the preset component rather than the card.
        if (TryComp<PresetIdCardComponent>(card.Owner, out var preset) && preset.JobName is { } presetJob)
        {
            job = presetJob;
            return true;
        }

        job = default;
        return false;
    }

    /// <summary>
    /// Whether the visitor's ID card belongs to a department or job the contraband prototype allows.
    /// </summary>
    private bool IsAllowedByCard(ContrabandComponent contraband, Entity<IdCardComponent>? card)
    {
        if (card is not { } idCard)
            return false;

        foreach (var department in idCard.Comp.JobDepartments)
        {
            foreach (var allowed in contraband.AllowedDepartments)
            {
                if (allowed == department)
                    return true;
            }
        }

        if (contraband.AllowedJobs.Count == 0)
            return false;

        if (TryGetCardJob(idCard, out var job))
        {
            foreach (var allowed in contraband.AllowedJobs)
            {
                if (allowed == job)
                    return true;
            }
        }

        // Preset cards without a job prototype still carry a localized title.
        var title = idCard.Comp.LocalizedJobTitle;
        if (string.IsNullOrWhiteSpace(title))
            return false;

        foreach (var id in contraband.AllowedJobs)
        {
            if (_prototypes.TryIndex(id, out var jobProto)
                && string.Equals(jobProto.LocalizedName, title, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>Full name from the ID card, falling back to the entity name.</summary>
    private string ResolveVisitorName(EntityUid uid, Entity<IdCardComponent>? card)
    {
        if (card is { } idCard && !string.IsNullOrWhiteSpace(idCard.Comp.FullName))
            return idCard.Comp.FullName!;

        return Identity.Name(uid, EntityManager);
    }
}