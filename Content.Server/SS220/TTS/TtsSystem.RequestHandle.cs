using Content.Shared.Chat;
using Content.Shared.SS220.Language.Systems;
using Content.Shared.SS220.TTS;
using Content.Shared.SS220.TTS.Systems;
using Content.Shared.SS220.TTS.Prototypes;
using System.Threading.Tasks;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    /// <summary>
    /// Starts asynchronous handling of the <paramref name="request"/>.
    /// </summary>
    public void RunTtsRequestHandle(ITtsRequest request)
    {
        _ = HandleTtsRequestSafely(request);
    }

    private async Task HandleTtsRequestSafely(ITtsRequest request)
    {
        try
        {
            await HandleTtsRequest(request);
        }
        catch (Exception e)
        {
            Log.Error(e.ToString());
        }
    }

    // Only synthesis runs on a worker. Await resumes on the game thread for ECS and network access.
    private Task<TtsResponse.Reference?> SynthesizeAsync(string text, TtsVoicePrototype voice, TtsKind kind)
    {
        return Task.Run(() => ConvertTextToSpeech(text, voice, kind));
    }

    public Task HandleTtsRequest(ITtsRequest request)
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

    private async Task HandleSayRequest(TtsSayRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return;

        var validReceivers = CaptureReceivers(request.Receivers);
        if (validReceivers.Count == 0)
            return;

        using var ttsResponce = await SynthesizeAsync(request.Text, request.SpeakerData.Voice, TtsKind.Say);
        if (!ttsResponce.TryGetValue(out var audioData))
            return;

        var msg = new MsgPlayTts(new PlayTtsMessageData
        {
            TtsData = audioData,
            TtsMetadata = new TtsMetadata()
            {
                Provider = request.SpeakerData.Voice.Provider,
                Kind = TtsKind.Say,
                Source = request.SpeakerData.NetSpeaker,
                PlayEntity = request.SpeakerData.NetSpeaker
            }
        });

        SendTtsMessage(msg, validReceivers);
    }

    private async Task HandleWhisperRequest(TtsWhisperRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return;

        var xforms = GetEntityQuery<TransformComponent>();
        if (!xforms.TryComp(request.SpeakerData.Speaker, out var source))
            return;

        var sourcePos = _xforms.GetWorldPosition(source, xforms);
        var textReceivers = new List<TtsReceiver>();
        var obfTextReceivers = new List<TtsReceiver>();
        var muffledRangeSqr = SharedChatSystem.WhisperMuffledRange * SharedChatSystem.WhisperMuffledRange;
        var clearRangeSqr = SharedChatSystem.WhisperClearRange * SharedChatSystem.WhisperClearRange;
        foreach (var session in request.Receivers)
        {
            if (!TryCaptureReceiver(session, out var receiver) || !xforms.TryComp(receiver.Listener, out var xform))
                continue;

            var distanceSqr = (sourcePos - _xforms.GetWorldPosition(xform, xforms)).LengthSquared();
            if (distanceSqr > muffledRangeSqr)
                continue;

            if (distanceSqr > clearRangeSqr)
                obfTextReceivers.Add(receiver);
            else
                textReceivers.Add(receiver);
        }

        if (textReceivers.Count > 0)
        {
            using var ttsResponce = await SynthesizeAsync(request.Text, request.SpeakerData.Voice, TtsKind.Whisper);
            if (ttsResponce.TryGetValue(out var audioData))
            {
                var msg = new MsgPlayTts(new PlayTtsMessageData
                {
                    TtsData = audioData,
                    TtsMetadata = new TtsMetadata()
                    {
                        Provider = request.SpeakerData.Voice.Provider,
                        Kind = TtsKind.Whisper,
                        Source = request.SpeakerData.NetSpeaker,
                        PlayEntity = request.SpeakerData.NetSpeaker
                    }
                });

                SendTtsMessage(msg, textReceivers);
            }
        }

        if (obfTextReceivers.Count > 0)
        {
            using var obfTtsResponce = await SynthesizeAsync(request.ObfuscatedText, request.SpeakerData.Voice, TtsKind.Whisper);
            if (obfTtsResponce.TryGetValue(out var obfAudioData))
            {
                var obfMsg = new MsgPlayTts(new PlayTtsMessageData
                {
                    TtsData = obfAudioData,
                    TtsMetadata = new TtsMetadata()
                    {
                        Provider = request.SpeakerData.Voice.Provider,
                        Kind = TtsKind.Whisper,
                        Source = request.SpeakerData.NetSpeaker,
                        PlayEntity = request.SpeakerData.NetSpeaker
                    }
                });

                SendTtsMessage(obfMsg, obfTextReceivers);
            }
        }
    }

    private async Task HandleRadioRequest(TtsRadioRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return;

        var validReceivers = new List<(TtsReceiver Receiver, NetEntity PlayEntity)>(request.Receivers.Count);
        foreach (var recipient in request.Receivers)
        {
            if (_playerManager.TryGetSessionByEntity(recipient.Actor, out var session)
                && TryCaptureReceiver(session, out var receiver)
                && TryGetNetEntity(recipient.PlayTarget.EntityId, out var playEntity))
            {
                validReceivers.Add((receiver, playEntity.Value));
            }
        }

        if (validReceivers.Count == 0)
            return;

        using var ttsResponce = await SynthesizeAsync(request.Text, request.SpeakerData.Voice, TtsKind.Radio);
        if (!ttsResponce.TryGetValue(out var audioData))
            return;

        foreach (var (receiver, playEntity) in validReceivers)
        {
            if (!CanReceiveTts(receiver))
                continue;

            var msg = new MsgPlayTts(new PlayTtsMessageData
            {
                TtsData = audioData,
                TtsMetadata = new TtsMetadata
                {
                    Provider = request.SpeakerData.Voice.Provider,
                    Kind = TtsKind.Radio,
                    ChannelPrototype = request.ChannelPrototype,
                    Source = request.SpeakerData.NetSpeaker,
                    PlayEntity = playEntity
                }
            });

            _netManager.ServerSendMessage(msg, receiver.Session.Channel);
        }
    }

    private async Task HandleAnnouncementRequest(TtsAnnouncementRequest request)
    {
        if (!TtsEnabled)
            return;

        var validReceivers = CaptureReceivers(request.Receivers);
        if (validReceivers.Count == 0)
            return;

        TtsResponse.Reference? responce = null;
        try
        {
            var ttsMeta = new TtsMetadata()
            {
                Kind = TtsKind.Announce,
                Provider = request.Voice?.Provider,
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

            if (IsAnyProviderEnabled() && request.Text != null && request.Voice != null && request.Text.Length <= _maxAnnounceMessageChars)
            {
                responce = await SynthesizeAsync(request.Text, request.Voice, TtsKind.Announce);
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
                return;

            SendTtsMessage(msg, validReceivers);
        }
        finally
        {
            responce?.Dispose();
        }
    }

    private async Task HandleTelepathyRequest(TtsTelepathyRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return;

        var validReceivers = new List<TtsReceiver>(request.Receivers.Count);
        foreach (var session in request.Receivers)
        {
            if (!TryCaptureReceiver(session, out var receiver) || receiver.Listener is not { } listener)
                continue;

            var ev = new TelepathyTtsSendAttemptEvent(listener, request.ChannelPrototype);
            RaiseLocalEvent(listener, ev);
            if (!ev.Cancelled)
                validReceivers.Add(receiver);
        }

        if (validReceivers.Count == 0)
            return;

        using var responce = await SynthesizeAsync(request.Text, request.SpeakerData.Voice, TtsKind.Telepathy);
        if (!responce.TryGetValue(out var audioData))
            return;

        foreach (var receiver in validReceivers)
        {
            if (!CanReceiveTts(receiver))
                continue;

            var msg = new MsgPlayTts(new PlayTtsMessageData
            {
                TtsData = audioData,
                TtsMetadata = new TtsMetadata()
                {
                    Kind = TtsKind.Telepathy,
                    Provider = request.SpeakerData.Voice.Provider,
                    Source = request.SpeakerData.NetSpeaker,
                    PlayEntity = GetNetEntity(receiver.Listener),
                    ChannelPrototype = request.ChannelPrototype,
                }
            });

            _netManager.ServerSendMessage(msg, receiver.Session.Channel);
        }
    }

    private async Task HandleVoiceTestRequest(TtsVoiceTestRequest request)
    {
        if (!TtsEnabled || !IsAnyProviderEnabled() || request.Text.Length > _maxMessageChars)
            return;

        var validReceivers = CaptureReceivers(request.Receivers);
        if (validReceivers.Count == 0)
            return;

        using var responce = await SynthesizeAsync(request.Text, request.Voice, TtsKind.VoiceTest);
        if (!responce.TryGetValue(out var audioData))
            return;

        var msg = new MsgPlayTts(new PlayTtsMessageData
        {
            TtsData = audioData,
            TtsMetadata = new TtsMetadata()
            {
                Kind = TtsKind.VoiceTest,
                Provider = request.Voice.Provider
            }
        });

        SendTtsMessage(msg, validReceivers);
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
