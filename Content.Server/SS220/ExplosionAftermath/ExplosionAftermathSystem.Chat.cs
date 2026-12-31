// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Server.Radio.Components;
using Content.Server.Radio.EntitySystems;
using Content.Server.Silicons.StationAi;
using Content.Server.SurveillanceCamera;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Radio.Components;
using Content.Shared.SS220.ExplosionAftermath;

namespace Content.Server.SS220.ExplosionAftermath;

public sealed partial class ExplosionAftermathSystem
{
    private bool _hideAudibleChat;

    private void InitializeChat()
    {
        Subs.CVar(_config, CCVars.ExplosionHearingLossHideChat, value => _hideAudibleChat = value, true);
        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnChatRecipients,
            after: [typeof(SurveillanceCameraMicrophoneSystem), typeof(StationAiSystem)]);
        SubscribeLocalEvent<HeadsetComponent, RadioReceiveAttemptEvent>(OnHeadsetReceive,
            after: [typeof(HeadsetSystem)]);
        SubscribeLocalEvent<IntrinsicRadioReceiverComponent, RadioReceiveAttemptEvent>(OnIntrinsicReceive,
            after: [typeof(HeadsetSystem)]);
    }

    private void OnChatRecipients(ExpandICChatRecipientsEvent args)
    {
        if (!_hideAudibleChat || args.Channel is not (ChatChannel.Local or ChatChannel.Whisper))
            return;

        foreach (var (session, _) in args.Recipients)
        {
            if (session.AttachedEntity is { } listener && listener != args.Source && HasHearingLoss(listener))
                args.Recipients.Remove(session);
        }
    }

    // Handheld speakers relay a whisper, so filter their listeners individually in OnChatRecipients.
    private void OnHeadsetReceive(Entity<HeadsetComponent> ent, ref RadioReceiveAttemptEvent args)
    {
        if (_hideAudibleChat && !args.Cancelled && HasHearingLoss(Transform(ent).ParentUid))
            args.Cancelled = true;
    }

    private void OnIntrinsicReceive(Entity<IntrinsicRadioReceiverComponent> ent, ref RadioReceiveAttemptEvent args)
    {
        if (_hideAudibleChat && !args.Cancelled && HasHearingLoss(ent.Owner))
            args.Cancelled = true;
    }

    private bool HasHearingLoss(EntityUid uid)
    {
        return _status.HasStatusEffect(uid, BlastHearingLossComponent.EffectPrototype);
    }
}
