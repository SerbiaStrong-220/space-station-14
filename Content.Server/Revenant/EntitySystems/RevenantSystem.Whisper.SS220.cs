// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Revenant;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private IChatManager _socialChat = default!;
    private const int WhisperLength = 100;

    private void InitializeWhisper()
    {
        SubscribeLocalEvent<RevenantComponent, RevenantWhisperActionEvent>(OnRevenantWhisper);
    }

    private void OnRevenantWhisper(EntityUid uid, RevenantComponent component, RevenantWhisperActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<ActorComponent>(uid, out var actor))
            return;

        var session = actor.PlayerSession;
        var target = args.Target;
        var action = args.Action.Owner;
        if (!CanContinueSocialAction<RevenantWhisperActionEvent>(uid, action, session, 0, out _) ||
            !TryGetWhisperRecipient(uid, target, out var recipient))
        {
            _popup.PopupEntity(Loc.GetString("revenant-whisper-unavailable"), uid, uid);
            return;
        }

        var expires = _horrorTiming.RealTime + SocialDialogTimeout;
        if (!TryBeginSocialDialog(uid, session, out var token))
            return;

        // Opening an input dialog is not a performed action: Handled would start the use delay prematurely.
        _socialDialog.OpenDialog<string>(session,
            Loc.GetString("revenant-whisper-title", ("target", Identity.Name(target, EntityManager))),
            Loc.GetString("revenant-whisper-description"),
            Loc.GetString("revenant-whisper-prompt"),
            text =>
            {
                if (!FinishSocialDialog(session, token) || _horrorTiming.RealTime >= expires ||
                    !CanContinueSocialAction<RevenantWhisperActionEvent>(uid, action, session, 0, out _) ||
                    !TryGetWhisperRecipient(uid, target, out var currentRecipient) || currentRecipient != recipient)
                    return;

                text = text.Trim();
                if (!IsValidWhisper(text))
                {
                    _popup.PopupEntity(Loc.GetString("revenant-whisper-invalid"), uid, uid);
                    return;
                }

                var escaped = FormattedMessage.EscapeText(text);
                var received = Loc.GetString("revenant-whisper-received", ("message", escaped));
                var sent = Loc.GetString("revenant-whisper-sent", ("target", FormattedMessage.EscapeText(Identity.Name(target, EntityManager))), ("message", escaped));
                // No public speech, impersonation, or disclosure of the sender's entity to the recipient.
                _socialChat.ChatMessageToOne(ChatChannel.Telepathy, text, received, EntityUid.Invalid, false, recipient.Channel);
                _socialChat.ChatMessageToOne(ChatChannel.Telepathy, text, sent, EntityUid.Invalid, false, session.Channel);
                _socialLogs.Add(LogType.Chat, LogImpact.Low, $"Revenant whisper from {ToPrettyString(uid):user} to {ToPrettyString(target):target}: {text}");
                CompleteSocialAction(uid, action);
            },
            () => FinishSocialDialog(session, token), maxLength: WhisperLength, timeout: SocialDialogTimeout);
    }

    private bool TryGetWhisperRecipient(EntityUid uid, EntityUid target, out ICommonSession session)
    {
        session = default!;
        if (target == uid || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return false;

        if (HasComp<RevenantComponent>(target) || HasComp<GhostComponent>(target) || HasComp<SpectralComponent>(target) ||
            !(_mobState.IsAlive(target) || _mobState.IsCritical(target)))
            return false;

        if (!TryComp<ActorComponent>(target, out var actor) || actor.PlayerSession.Status != SessionStatus.InGame ||
            actor.PlayerSession.AttachedEntity != target)
            return false;

        if (!_harvestMind.TryGetMind(target, out _, out var mind) || mind.UserId != actor.PlayerSession.UserId ||
            _revenantContainers.IsEntityInContainer(target))
            return false;

        if (!SocialPointReachable(uid, Transform(target).Coordinates, target))
            return false;

        session = actor.PlayerSession;
        return true;
    }

    internal static bool IsValidWhisper(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > WhisperLength)
            return false;

        foreach (var character in text)
        {
            if (char.IsControl(character) || char.IsSurrogate(character) ||
                char.GetUnicodeCategory(character) == UnicodeCategory.Format ||
                (char.IsWhiteSpace(character) && character != ' '))
                return false;
        }

        return true;
    }
}
