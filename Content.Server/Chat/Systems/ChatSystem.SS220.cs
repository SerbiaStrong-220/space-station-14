// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Audio;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.IdentityManagement;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Content.Shared.Speech;
using Content.Shared.SS220.Language.Systems;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    //SS220-acoustic-speech begin
    [Dependency] private SpeechAudibilitySystem _speechAudibility = default!;
    [Dependency] private SharedContainerSystem _speechContainers = default!;
    //SS220-acoustic-speech end

    private void SendInVoiceRangeWithLanguage(
        LanguageMessage languageMessage,
        string name,
        string verb,
        SpeechVerbPrototype speech,
        EntityUid source,
        ChatTransmitRange range)
    {
        //SS220-acoustic-speech begin
        var speechRange = VoiceRange * _speechAudibility.RangeMultiplier;
        var candidateRange = MathF.Max(MathF.Max(speechRange, _speechAudibility.RoomRange), ExamineSystemShared.ExamineRange);
        foreach (var (session, data) in GetRecipients(source, candidateRange))
        //SS220-acoustic-speech end
        {
            var entRange = MessageRangeCheck(session, data, range);
            if (entRange == MessageRangeCheckResult.Disallowed)
                continue;

            if (session.AttachedEntity is not { Valid: true } listener)
                continue;

            //SS220-acoustic-speech begin
            if (!data.Observer && !_speechAudibility.CanHear(source, listener, speechRange, allowRoomRange: true))
            {
                SendUnheardSpeech(source, listener, session, entRange == MessageRangeCheckResult.HideChat);
                continue;
            }
            //SS220-acoustic-speech end

            var scrambledMessage = languageMessage.GetMessage(listener, true);
            var entHideChat = entRange == MessageRangeCheckResult.HideChat;
            var wrappedMessage = WrapSpokenMessage(scrambledMessage, name, verb, speech);
            _chatManager.ChatMessageToOne(ChatChannel.Local, scrambledMessage, wrappedMessage, source, entHideChat, session.Channel);
        }

        var sourceMessage = languageMessage.GetMessage(source, false);
        var sourceWrappedMessage = WrapSpokenMessage(sourceMessage, name, verb, speech);
        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Local, sourceMessage, sourceWrappedMessage, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));
    }

    //SS220-acoustic-speech begin
    private void SendUnheardSpeech(EntityUid source, EntityUid listener, ICommonSession session, bool hideChat)
    {
        if (TryComp<BlindableComponent>(listener, out var blind) && blind.IsBlind)
            return;

        var visibilityMask = TryComp<EyeComponent>(listener, out var eye) ? eye.VisibilityMask : EyeComponent.DefaultVisibilityMask;
        var sourceMask = MetaData(source).VisibilityMask;
        if ((visibilityMask & sourceMask) != sourceMask ||
            !_speechContainers.IsInSameOrTransparentContainer(listener, source, userSeeInsideSelf: true) ||
            !_examineSystem.InRangeUnOccluded(listener, source, _examineSystem.GetExaminerRange(listener)))
            return;

        // Never put the original words in either the chat payload or the speech bubble.
        var message = Loc.GetString("chat-acoustic-unheard-speech");
        var wrappedMessage = Loc.GetString("chat-acoustic-unheard-speech-wrap",
            ("entityName", FormattedMessage.EscapeText(Identity.Name(source, EntityManager))));
        _chatManager.ChatMessageToOne(ChatChannel.Whisper, message, wrappedMessage, source, hideChat, session.Channel);
    }
    //SS220-acoustic-speech end

    private string WrapSpokenMessage(string message, string name, string verb, SpeechVerbPrototype speech)
    {
        var wrapId = speech.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message";
        return Loc.GetString(wrapId,
            ("entityName", name),
            ("verb", verb),
            ("fontType", speech.FontId),
            ("fontSize", speech.FontSize),
            ("message", message));
    }
}
