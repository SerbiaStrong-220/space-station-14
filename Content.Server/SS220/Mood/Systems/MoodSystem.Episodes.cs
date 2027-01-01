// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Rejuvenate;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem
{
    private static readonly EntProtoId TreatmentEffect = "StatusEffectMoodTreatment";
    private static readonly TimeSpan EpisodeUpdateInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WorkPopupInterval = TimeSpan.FromSeconds(3);

    private void InitializeEpisodes()
    {
        SubscribeLocalEvent<MoodEpisodeComponent, RejuvenateEvent>(OnEpisodeRejuvenate);
    }

    private void OnEpisodeRejuvenate(Entity<MoodEpisodeComponent> ent, ref RejuvenateEvent args)
    {
        ResetEpisode(ent.Comp);
        ent.Comp.NextCheck = _timing.CurTime + ent.Comp.CheckInterval;
    }

    private void UpdateEpisodes()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MoodComponent, MoodEpisodeComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mood, out var episode, out var meta))
        {
            if (meta.EntityPaused || now < episode.NextUpdate)
                continue;

            var previousUpdate = episode.NextUpdate - EpisodeUpdateInterval;
            episode.NextUpdate = now + EpisodeUpdateInterval;
            if (!mood.Active)
            {
                episode.NextCheck = now + episode.CheckInterval;
                episode.RecoveryProgress = TimeSpan.Zero;
                continue;
            }

            var elapsed = now - previousUpdate;
            var treated = TimeSpan.Zero;
            if (_status.TryGetStatusEffect(uid, TreatmentEffect, out var effect) &&
                TryComp<StatusEffectComponent>(effect, out var treatment) && treatment.Applied &&
                treatment.EndEffectTime is { } end)
            {
                var start = treatment.StartEffectTime > previousUpdate ? treatment.StartEffectTime : previousUpdate;
                end = end < now ? end : now;
                if (end > start)
                    treated = end - start;
            }

            if (treated > TimeSpan.Zero)
            {
                if (episode.Stage != MoodEpisodeStage.None)
                    episode.TreatmentProgress = TimeSpan.FromSeconds(Math.Min(episode.RequiredTreatment.TotalSeconds,
                        (episode.TreatmentProgress + treated).TotalSeconds));
                var change = Math.Min(episode.TreatmentSanityCap - mood.Sanity,
                    episode.TreatmentSanityPerSecond * (float) treated.TotalSeconds);
                if (change > 0f)
                    _mood.TryAdjustSanity((uid, mood), change);
            }

            if (TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState != MobState.Alive)
            {
                episode.NextCheck = now + episode.CheckInterval;
                episode.RecoveryProgress = TimeSpan.Zero;
                continue;
            }

            if (episode.Stage != MoodEpisodeStage.None)
            {
                if (mood.Sanity >= episode.RecoverySanity &&
                    (episode.Stage != MoodEpisodeStage.Deep || episode.TreatmentProgress >= episode.RequiredTreatment))
                    episode.RecoveryProgress += elapsed;
                else
                    episode.RecoveryProgress = TimeSpan.Zero;

                if (episode.RecoveryProgress >= episode.RecoveryDuration)
                {
                    ResetEpisode(episode);
                    episode.NextCheck = now + episode.CheckInterval;
                    _popup.PopupEntity(Loc.GetString("mood-episode-recovered"), uid, uid);
                    continue;
                }

                if (episode.Stage == MoodEpisodeStage.Depressive && mood.Sanity < episode.DeepeningSanity)
                    episode.LowSanityDuration += elapsed - treated;
            }

            if (now < episode.NextCheck)
                continue;
            // No catch-up rolls after suspension or a long server frame.
            episode.NextCheck = now + episode.CheckInterval;
            if (treated > TimeSpan.Zero)
                continue;

            if (episode.Stage == MoodEpisodeStage.None)
            {
                var chance = episode.MaximumChance * Math.Clamp(
                    (episode.RiskSanity - mood.Sanity) / Math.Max(episode.RiskSanity, 1f), 0f, 1f);
                if (chance <= 0f || !_random.Prob(chance))
                    continue;

                ResetEpisode(episode);
                episode.Stage = MoodEpisodeStage.Depressive;
                _popup.PopupEntity(Loc.GetString("mood-episode-started"), uid, uid);
            }
            else if (episode.Stage == MoodEpisodeStage.Depressive && mood.Sanity < episode.DeepeningSanity &&
                     episode.LowSanityDuration >= episode.DeepeningDelay)
            {
                var progress = Math.Clamp((episode.LowSanityDuration - episode.DeepeningDelay).TotalSeconds /
                    Math.Max(episode.DeepeningRamp.TotalSeconds, 1), 0, 1);
                var chance = episode.InitialDeepeningChance +
                    (episode.MaximumDeepeningChance - episode.InitialDeepeningChance) * (float) progress;
                if (!_random.Prob(chance))
                    continue;

                episode.Stage = MoodEpisodeStage.Deep;
                episode.TreatmentProgress = TimeSpan.Zero;
                episode.RecoveryProgress = TimeSpan.Zero;
                _popup.PopupEntity(Loc.GetString("mood-episode-deepened"), uid, uid);
            }
        }
    }

    private static void ResetEpisode(MoodEpisodeComponent episode)
    {
        episode.Stage = MoodEpisodeStage.None;
        episode.LowSanityDuration = TimeSpan.Zero;
        episode.RecoveryProgress = TimeSpan.Zero;
        episode.TreatmentProgress = TimeSpan.Zero;
    }

    private bool IsWorkBlocked(Entity<MoodComponent> ent)
    {
        if (!ent.Comp.Active || !TryComp<MoodEpisodeComponent>(ent, out var episode) ||
            episode.Stage == MoodEpisodeStage.None)
            return false;

        if (_timing.CurTime >= episode.NextWorkPopup)
        {
            episode.NextWorkPopup = _timing.CurTime + WorkPopupInterval;
            _popup.PopupEntity(Loc.GetString("mood-too-tired"), ent, ent);
        }
        return true;
    }
}
