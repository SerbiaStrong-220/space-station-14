// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Chat;
using Content.Shared.Drunk;
using Content.Shared.Nutrition.Components;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem
{
    [Dependency] private StatusEffectsSystem _status = default!;

    private void OnAlert(Entity<MoodComponent> ent, ref MoodAlertEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(ent, out var actor) || _timing.CurTime < ent.Comp.NextInspection ||
            !TryGetStatusReport((ent.Owner, ent.Comp), out var report))
            return;

        args.Handled = true;
        ent.Comp.NextInspection = _timing.CurTime + TimeSpan.FromSeconds(1);
        _chat.ChatMessageToOne(ChatChannel.Server, report.ToString(), report.ToMarkup(), ent.Owner,
            false, actor.PlayerSession.Channel, colorOverride: Color.White);
    }

    /// <summary>
    /// Builds the owner's IC self-assessment without sending it or exposing scores and effect timers.
    /// </summary>
    public bool TryGetStatusReport(Entity<MoodComponent?> ent, out FormattedMessage report)
    {
        report = new FormattedMessage();
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return false;

        var mentalState = Loc.GetString($"mood-sanity-feeling-{ent.Comp.MentalState}");
        report.PushColor(Color.LightBlue);
        report.AddText(Loc.GetString("mood-report-title", ("state", mentalState)));
        report.Pop();

        if (TryComp<HungerComponent>(ent, out var hunger))
        {
            var threshold = _hunger.GetHungerThreshold(hunger);
            AppendReportLine(report, "mood-report-hunger", Loc.GetString($"mood-hunger-feeling-{threshold}"),
                threshold <= HungerThreshold.Starving ? Color.OrangeRed : Color.LightBlue);
        }

        if (_status.TryGetMaxTime<DrunkStatusEffectComponent>(ent.Owner, out var drunk))
        {
            var power = drunk.EndEffectTime is { } end ? (end - _timing.CurTime).TotalSeconds : double.PositiveInfinity;
            if (power >= 1)
            {
                var feeling = power switch
                {
                    <= 10 => "mood-drunk-feeling-tipsy",
                    <= 21 => "mood-drunk-feeling-light",
                    <= 41 => "mood-drunk-feeling-drunk",
                    <= 61 => "mood-drunk-feeling-heavy",
                    <= 81 => "mood-drunk-feeling-very-heavy",
                    _ => "mood-drunk-feeling-extreme",
                };
                AppendReportLine(report, "mood-report-drunk", Loc.GetString(feeling),
                    power > 61 ? Color.OrangeRed : Color.LightBlue);
            }
        }

        AppendReportLine(report, "mood-report-sanity", mentalState,
            ent.Comp.MentalState <= SanityLevel.Unstable ? Color.OrangeRed : Color.LightGreen);
        AppendReportLine(report, "mood-report-mood", Loc.GetString($"mood-feeling-{ent.Comp.Mood}"),
            ent.Comp.Mood < MoodLevel.Indifferent ? Color.OrangeRed :
            ent.Comp.Mood == MoodLevel.Indifferent ? Color.Gray : Color.LightGreen);
        if (TryComp<MoodEpisodeComponent>(ent, out var episode) && episode.Stage != MoodEpisodeStage.None)
            AppendReportLine(report, "mood-report-episode", Loc.GetString($"mood-episode-feeling-{episode.Stage}"), Color.OrangeRed);
        report.AddText("\n");
        report.PushColor(Color.LightBlue);
        report.AddText(Loc.GetString("mood-report-modifiers"));
        report.Pop();

        var hasModifiers = false;
        foreach (var effect in ent.Comp.Moodlets.Values)
        {
            if (!TryComp<MoodletComponent>(effect, out var moodlet))
                continue;

            hasModifiers = true;
            report.AddText("\n");
            report.PushColor(moodlet.Change > 0 ? Color.LightGreen : moodlet.Change < 0 ? Color.OrangeRed : Color.Gray);
            report.AddText(Loc.GetString("mood-report-modifier", ("description", Loc.GetString(moodlet.Description))));
            report.Pop();
        }

        if (!hasModifiers)
        {
            report.AddText("\n");
            report.PushColor(Color.Gray);
            report.AddText(Loc.GetString("mood-report-no-modifiers"));
            report.Pop();
        }
        return true;
    }

    private void AppendReportLine(FormattedMessage report, LocId label, string feeling, Color color)
    {
        report.AddText("\n");
        report.PushColor(color);
        report.AddText(Loc.GetString(label, ("feeling", feeling)));
        report.Pop();
    }
}
