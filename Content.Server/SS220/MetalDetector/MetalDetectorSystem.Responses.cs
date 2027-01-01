// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Emag.Systems;
using Content.Shared.SS220.MetalDetector;

namespace Content.Server.SS220.MetalDetector;

public sealed partial class MetalDetectorSystem
{
    private void InitializeResponses()
    {
        SubscribeLocalEvent<MetalDetectorComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    private void OnGotEmagged(Entity<MetalDetectorComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || ent.Comp.DisabledUntil != null)
            return;

        // A temporary bypass must not set the permanent Emagged flag.
        args.Repeatable = true;
        args.Handled = true;
        ent.Comp.DisabledUntil = _timing.CurTime + ent.Comp.EmagDuration;
        ent.Comp.ReactionEndsAt = TimeSpan.Zero;
        ent.Comp.NextFeedback = TimeSpan.Zero;
        EnsureComp<MetalDetectorPendingVisualComponent>(ent.Owner);
        UpdateVisualState(ent.Owner);
    }

    private void Alarm(Entity<MetalDetectorComponent> ent)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextFeedback)
            return;

        ent.Comp.NextFeedback = now + ent.Comp.FeedbackCooldown;
        ent.Comp.ReactionEndsAt = now + ent.Comp.ReactionDuration;
        _audio.PlayPvs(ent.Comp.Beep, ent.Owner);
        SetVisualState(ent.Owner, MetalDetectorVisualState.Alarm);
        EnsureComp<MetalDetectorPendingVisualComponent>(ent.Owner);
    }
}
