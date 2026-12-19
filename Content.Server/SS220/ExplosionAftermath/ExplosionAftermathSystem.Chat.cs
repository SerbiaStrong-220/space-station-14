// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.SS220.ExplosionAftermath;
using Robust.Server.Player;

namespace Content.Server.SS220.ExplosionAftermath;

public sealed partial class ExplosionAftermathSystem
{
    [Dependency] private IPlayerManager _players = default!;

    private bool _hideAudibleChat;

    private void InitializeChat()
    {
        Subs.CVar(_config, CCVars.ExplosionHearingLossHideChat, value => _hideAudibleChat = value, true);
        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnChatRecipients);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceiveAttempt);
    }

    private void OnChatRecipients(ExpandICChatRecipientsEvent args)
    {
        if (!_hideAudibleChat || args.Channel is not (ChatChannel.Local or ChatChannel.Whisper))
            return;

        // Iterate sessions, not the dictionary being modified. Keep the speaker's own message.
        foreach (var session in _players.Sessions)
        {
            if (!args.Recipients.ContainsKey(session) || session.AttachedEntity is not { } listener || listener == args.Source || !HasHearingLoss(listener))
                continue;

            args.Recipients.Remove(session);
        }
    }

    private void OnRadioReceiveAttempt(ref RadioReceiveAttemptEvent args)
    {
        if (!_hideAudibleChat || args.Cancelled)
            return;

        if (HasHearingLoss(args.RadioReceiver)
            || TryComp(args.RadioReceiver, out TransformComponent? xform) && HasHearingLoss(xform.ParentUid))
        {
            args.Cancelled = true;
        }
    }

    private bool HasHearingLoss(EntityUid uid)
    {
        return _status.HasStatusEffect(uid, BlastHearingLossComponent.EffectPrototype);
    }
}
