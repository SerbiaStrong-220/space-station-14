// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.SS220.TTS.Components;
using Content.Shared.SS220.TTS.Components;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    private static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Checks whether the request repeats the speaker's recent phrase and filters out
    /// recipients that already heard it. Returns false when the request is not subject
    /// to deduplication.
    /// </summary>
    private bool TryPrepareSpokenRequest(
        ITtsRequest request,
        out ITtsRequest? preparedRequest,
        out EntityUid speaker,
        out int generation,
        out List<NetUserId> receiverIds)
    {
        preparedRequest = null;
        speaker = default;
        generation = 0;
        receiverIds = [];

        if (!TryGetSpokenKey(request, out speaker, out var kind, out var text, out var channel))
            return false;

        if (!TryComp<TtsComponent>(speaker, out _))
            return false;

        var state = EnsureComp<TtsSpokenStateComponent>(speaker);
        var now = _gameTiming.CurTime;

        if (state.Kind != kind || state.Text != text || state.Channel != channel || now - state.LastSpokenAt >= RepeatWindow)
        {
            state.Kind = kind;
            state.Text = text;
            state.Channel = channel;
            state.Generation++;
            state.SpokenTo.Clear();
        }

        state.LastSpokenAt = now;

        if (!TryFilterRequest(request, state, out preparedRequest, receiverIds) || receiverIds.Count == 0)
        {
            preparedRequest = null;
            return true;
        }

        foreach (var receiverId in receiverIds)
            state.SpokenTo.Add(receiverId);

        generation = state.Generation;
        return true;
    }

    /// <summary>
    /// Allows the next request to be delivered again after a failed delivery attempt.
    /// </summary>
    private void RollbackSpokenRecipients(EntityUid speaker, int generation, List<NetUserId> receiverIds)
    {
        if (!TryComp<TtsSpokenStateComponent>(speaker, out var state) || state.Generation != generation)
            return;

        foreach (var receiverId in receiverIds)
            state.SpokenTo.Remove(receiverId);
    }

    private bool TryFilterRequest(
        ITtsRequest request,
        TtsSpokenStateComponent state,
        out ITtsRequest? filteredRequest,
        List<NetUserId> receiverIds)
    {
        switch (request)
        {
            case TtsSayRequest say:
            {
                var receivers = FilterReceivers(say.Receivers, state, receiverIds);
                filteredRequest = new TtsSayRequest
                {
                    SpeakerData = say.SpeakerData,
                    Text = say.Text,
                    Receivers = receivers
                };
                return receivers.Count > 0;
            }
            case TtsWhisperRequest whisper:
            {
                var receivers = FilterReceivers(whisper.Receivers, state, receiverIds);
                filteredRequest = new TtsWhisperRequest
                {
                    SpeakerData = whisper.SpeakerData,
                    Text = whisper.Text,
                    ObfuscatedText = whisper.ObfuscatedText,
                    Receivers = receivers
                };
                return receivers.Count > 0;
            }
            case TtsRadioRequest radio:
            {
                var receivers = new List<RadioEventReceiver>();
                foreach (var receiver in radio.Receivers)
                {
                    if (!_playerManager.TryGetSessionByEntity(receiver.Actor, out var session) ||
                        !IsValidReceiver(session) ||
                        state.SpokenTo.Contains(session.UserId))
                        continue;

                    receivers.Add(receiver);
                    receiverIds.Add(session.UserId);
                }

                filteredRequest = new TtsRadioRequest
                {
                    SpeakerData = radio.SpeakerData,
                    Text = radio.Text,
                    ChannelPrototype = radio.ChannelPrototype,
                    Receivers = receivers
                };
                return receivers.Count > 0;
            }
            case TtsTelepathyRequest telepathy:
            {
                var receivers = FilterReceivers(telepathy.Receivers, state, receiverIds);
                filteredRequest = new TtsTelepathyRequest
                {
                    SpeakerData = telepathy.SpeakerData,
                    Text = telepathy.Text,
                    ChannelPrototype = telepathy.ChannelPrototype,
                    Receivers = receivers
                };
                return receivers.Count > 0;
            }
            default:
                filteredRequest = null;
                return false;
        }
    }

    private HashSet<ICommonSession> FilterReceivers(
        HashSet<ICommonSession> receivers,
        TtsSpokenStateComponent state,
        List<NetUserId> receiverIds)
    {
        var result = new HashSet<ICommonSession>();
        foreach (var receiver in receivers)
        {
            if (!IsValidReceiver(receiver) || state.SpokenTo.Contains(receiver.UserId))
                continue;

            result.Add(receiver);
            receiverIds.Add(receiver.UserId);
        }

        return result;
    }

    private static bool TryGetSpokenKey(
        ITtsRequest request,
        out EntityUid speaker,
        out TtsKind kind,
        out string? text,
        out string? channel)
    {
        speaker = default;
        kind = default;
        text = null;
        channel = null;

        switch (request)
        {
            case TtsSayRequest say:
                speaker = say.SpeakerData.Speaker;
                kind = TtsKind.Say;
                text = say.Text;
                return true;
            case TtsWhisperRequest whisper:
                speaker = whisper.SpeakerData.Speaker;
                kind = TtsKind.Whisper;
                text = whisper.Text;
                return true;
            case TtsRadioRequest radio:
                speaker = radio.SpeakerData.Speaker;
                kind = TtsKind.Radio;
                text = radio.Text;
                channel = radio.ChannelPrototype;
                return true;
            case TtsTelepathyRequest telepathy:
                speaker = telepathy.SpeakerData.Speaker;
                kind = TtsKind.Telepathy;
                text = telepathy.Text;
                channel = telepathy.ChannelPrototype;
                return true;
            default:
                return false;
        }
    }
}
