using Content.Shared.Chat;
using Content.Shared.SS220.Language.Systems;
using Content.Shared.SS220.TTS;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Player;
using System.Linq;
using System.Threading.Tasks;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    /// <summary>
    /// Starts asynchronous handling of the <paramref name="request"/>.
    /// </summary>
    public void RunTtsRequestHandle(ITtsRequest request)
    {
        if (!TryPrepareSpokenRequest(request, out var preparedRequest, out var speaker, out var generation, out var receiverIds))
        {
            RunTaskWithTryCatch(() => HandleTtsRequest(request));
            return;
        }

        if (preparedRequest == null)
            return;

        RunTaskWithTryCatch(async () =>
        {
            var delivered = false;
            try
            {
                delivered = await HandleTtsRequest(preparedRequest);
            }
            finally
            {
                if (!delivered)
                    _taskManager.RunOnMainThread(() => RollbackSpokenRecipients(speaker, generation, receiverIds));
            }
        });
    }

    public Task<bool> HandleTtsRequest(ITtsRequest request)
    {
        return request switch
        {
            TtsSayRequest say => HandleSayRequest(say),
            TtsWhisperRequest whisper => HandleWhisperRequest(whisper),
            TtsRadioRequest radio => HandleRadioRequest(radio),
            TtsAnnouncementRequest announcement => HandleAnnouncementRequest(announcement),
            TtsTelepathyRequest telepathy => HandleTelepathyRequest(telepathy),
            TtsVoiceTestRequest voiceTest => HandleVoiceTestRequest(voiceTest),
            _ => throw new NotImplementedException(),
        };
    }

    private async Task<bool> HandleSayRequest(TtsSayRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return false;

        var validReceivers = ToValidReceivers(request.Receivers);
        if (!validReceivers.Any())
            return false;

        var (ttsAudio, provider) = await ConvertTextToSpeech(request.Text, request.SpeakerData.VoicePreferences, TtsKind.Say);
        using var ttsResponce = ttsAudio;
        if (!ttsResponce.TryGetValue(out var audioData))
            return false;

        var msg = new MsgPlayTts(new PlayTtsMessageData
        {
            TtsData = audioData,
            TtsMetadata = new TtsMetadata()
            {
                Provider = provider,
                Kind = TtsKind.Say,
                Source = request.SpeakerData.NetSpeaker,
                PlayEntity = request.SpeakerData.NetSpeaker
            }
        });

        foreach (var receiver in validReceivers)
            SendTtsMessage(msg, receiver);

        return true;
    }

    private async Task<bool> HandleWhisperRequest(TtsWhisperRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return false;

        var textReceivers = new List<ICommonSession>();
        var obfTextReceivers = new List<ICommonSession>();

        var muffledRangeSqr = SharedChatSystem.WhisperMuffledRange * SharedChatSystem.WhisperMuffledRange;
        var clearRangeSqr = SharedChatSystem.WhisperClearRange * SharedChatSystem.WhisperClearRange;
        foreach (var receiver in ToValidReceivers(request.Receivers))
        {
            if (!receiver.AttachedEntity.HasValue)
                continue;

            var xformQuery = GetEntityQuery<TransformComponent>();
            var sourcePos = _xforms.GetWorldPosition(xformQuery.GetComponent(request.SpeakerData.Speaker), xformQuery);

            var xform = xformQuery.GetComponent(receiver.AttachedEntity.Value);
            var distanceSqr = (sourcePos - _xforms.GetWorldPosition(xform, xformQuery)).LengthSquared();

            if (distanceSqr > muffledRangeSqr)
                continue;

            if (distanceSqr > clearRangeSqr)
                obfTextReceivers.Add(receiver);
            else
                textReceivers.Add(receiver);
        }

        var anySucceeded = false;
        var anyFailed = false;

        if (textReceivers.Count > 0)
        {
            var (ttsAudio, provider) = await ConvertTextToSpeech(request.Text, request.SpeakerData.VoicePreferences, TtsKind.Whisper);
            using var ttsResponce = ttsAudio;
            if (ttsResponce.TryGetValue(out var audioData))
            {
                var msg = new MsgPlayTts(new PlayTtsMessageData
                {
                    TtsData = audioData,
                    TtsMetadata = new TtsMetadata()
                    {
                        Provider = provider,
                        Kind = TtsKind.Whisper,
                        Source = request.SpeakerData.NetSpeaker,
                        PlayEntity = request.SpeakerData.NetSpeaker
                    }
                });

                foreach (var receiver in textReceivers)
                    SendTtsMessage(msg, receiver);
                anySucceeded = true;
            }
            else
            {
                anyFailed = true;
            }
        }

        if (obfTextReceivers.Count > 0)
        {
            var (obfAudio, provider) = await ConvertTextToSpeech(request.ObfuscatedText, request.SpeakerData.VoicePreferences, TtsKind.Whisper);
            using var obfTtsResponce = obfAudio;
            if (obfTtsResponce.TryGetValue(out var obfAudioData))
            {
                var obfMsg = new MsgPlayTts(new PlayTtsMessageData
                {
                    TtsData = obfAudioData,
                    TtsMetadata = new TtsMetadata()
                    {
                        Provider = provider,
                        Kind = TtsKind.Whisper,
                        Source = request.SpeakerData.NetSpeaker,
                        PlayEntity = request.SpeakerData.NetSpeaker
                    }
                });

                foreach (var receiver in obfTextReceivers)
                    SendTtsMessage(obfMsg, receiver);
                anySucceeded = true;
            }
            else
            {
                anyFailed = true;
            }
        }

        return anySucceeded && !anyFailed;
    }

    private async Task<bool> HandleRadioRequest(TtsRadioRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return false;

        List<(ICommonSession Session, EntityUid PlayEntity)> validReceivers = [];
        foreach (var receiver in request.Receivers)
        {
            if (!_playerManager.TryGetSessionByEntity(receiver.Actor, out var session))
                continue;

            if (!IsValidReceiver(session))
                continue;

            validReceivers.Add((session, receiver.PlayTarget.EntityId));
        }

        if (validReceivers.Count == 0)
            return false;

        var (ttsAudio, provider) = await ConvertTextToSpeech(request.Text, request.SpeakerData.VoicePreferences, TtsKind.Radio);
        using var ttsResponce = ttsAudio;
        if (!ttsResponce.TryGetValue(out var audioData))
            return false;

        foreach (var (session, playEntity) in validReceivers)
        {
            var msg = new MsgPlayTts(new PlayTtsMessageData
            {
                TtsData = audioData,
                TtsMetadata = new TtsMetadata
                {
                    Provider = provider,
                    Kind = TtsKind.Radio,
                    ChannelPrototype = request.ChannelPrototype,
                    Source = request.SpeakerData.NetSpeaker,
                    PlayEntity = GetNetEntity(playEntity)
                }
            });

            SendTtsMessage(msg, session);
        }

        return true;
    }

    private async Task<bool> HandleAnnouncementRequest(TtsAnnouncementRequest request)
    {
        if (!TtsEnabled)
            return false;

        var validReceivers = ToValidReceivers(request.Receivers);
        if (!validReceivers.Any())
            return false;

        TtsResponse.Reference? responce = null;
        try
        {
            var ttsMeta = new TtsMetadata()
            {
                Kind = TtsKind.Announce,
            };

            var msg = new MsgPlayTts();

            if (request.AnnouncementSound != null)
            {
                msg.Datas.Add(new PlayTtsMessageData
                {
                    TtsData = new TtsSoundSpecifierData(request.AnnouncementSound),
                    TtsMetadata = ttsMeta
                });
            }

            if (IsAnyProviderEnabled() && request.Text != null && request.VoicePreferences != null && request.Text.Length <= _maxAnnounceMessageChars)
            {
                var result = await ConvertTextToSpeech(request.Text, request.VoicePreferences, TtsKind.Announce);
                responce = result.Audio;
                ttsMeta.Provider = result.Provider;
                if (responce.TryGetValue(out var audioData))
                {
                    msg.Datas.Add(new PlayTtsMessageData
                    {
                        TtsData = audioData,
                        TtsMetadata = ttsMeta
                    });
                }
            }

            if (msg.Datas.Count == 0)
                return false;

            foreach (var receiver in validReceivers)
                SendTtsMessage(msg, receiver);
            return true;
        }
        finally
        {
            responce?.Dispose();
        }
    }

    private async Task<bool> HandleTelepathyRequest(TtsTelepathyRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return false;

        var validReceivers = ToValidReceivers(request.Receivers)
            .Where(x =>
            {
                if (x.AttachedEntity is not { } enitity)
                    return false;

                var ev = new TelepathyTtsSendAttemptEvent(enitity, request.ChannelPrototype);
                RaiseLocalEvent(enitity, ev);

                return !ev.Cancelled;
            });

        if (!validReceivers.Any())
            return false;

        var (ttsAudio, provider) = await ConvertTextToSpeech(request.Text, request.SpeakerData.VoicePreferences, TtsKind.Telepathy);
        using var responce = ttsAudio;
        if (!responce.TryGetValue(out var audioData))
            return false;

        foreach (var receiver in validReceivers)
        {
            var msg = new MsgPlayTts(new PlayTtsMessageData
            {
                TtsData = audioData,
                TtsMetadata = new TtsMetadata()
                {
                    Kind = TtsKind.Telepathy,
                    Provider = provider,
                    Source = request.SpeakerData.NetSpeaker,
                    PlayEntity = GetNetEntity(receiver.AttachedEntity),
                    ChannelPrototype = request.ChannelPrototype,
                }
            });

            SendTtsMessage(msg, receiver);
        }

        return true;
    }

    private async Task<bool> HandleVoiceTestRequest(TtsVoiceTestRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return false;

        var validReceivers = ToValidReceivers(request.Receivers);
        if (!validReceivers.Any())
            return false;

        using var responce = await ConvertTextToSpeech(request.Text, request.Voice, TtsKind.VoiceTest);
        if (!responce.TryGetValue(out var audioData))
            return false;

        var msg = new MsgPlayTts(new PlayTtsMessageData
        {
            TtsData = audioData,
            TtsMetadata = new TtsMetadata()
            {
                Kind = TtsKind.VoiceTest,
                Provider = request.Voice.Provider
            }
        });

        foreach (var receiver in validReceivers)
            SendTtsMessage(msg, receiver);

        return true;
    }

    private static IEnumerable<ITtsSpokeRequest> SplitRequestByLanguage(ITtsSpokeRequest request, LanguageMessage languageMessage)
    {
        Dictionary<string, ITtsSpokeRequest> result = [];

        foreach (var receiver in request.Receivers)
        {
            if (receiver.AttachedEntity is not { } entity)
                continue;

            var sanitizedText = languageMessage.GetMessage(entity, true, colored: false);

            if (result.TryGetValue(sanitizedText, out var exist))
                exist.Receivers.Add(receiver);
            else
            {
                ITtsSpokeRequest newRequest;
                switch (request)
                {
                    case TtsSayRequest sayRequest:
                        newRequest = new TtsSayRequest()
                        {
                            SpeakerData = sayRequest.SpeakerData,
                            Text = sanitizedText,
                            Receivers = [receiver]
                        };
                        break;

                    case TtsWhisperRequest whisperRequest:
                        newRequest = new TtsWhisperRequest()
                        {
                            SpeakerData = whisperRequest.SpeakerData,
                            Text = sanitizedText,
                            ObfuscatedText = languageMessage.GetObfuscatedMessage(entity, true),
                            Receivers = [receiver]
                        };
                        break;

                    default:
                        continue;
                }

                result[sanitizedText] = newRequest;
            }
        }

        return result.Values;
    }
}
