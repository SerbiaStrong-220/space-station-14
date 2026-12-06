using Content.Server.Chat.Systems;
using Content.Server.SS220.Audio;
using Content.Shared.Chat;
using Content.Shared.SS220.TTS;
using Content.Shared.SS220.TTS.Components;
using Content.Shared.SS220.TTS.Prototypes;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using System.Diagnostics.CodeAnalysis;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    [Dependency] private SpeechAudibilitySystem _speechAudibility = default!;

    private void InitializeEntityAPI()
    {
        SubscribeLocalEvent<TtsComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<TtsComponent, EntitySpokeEvent>(OnEntitySpoke);

        SubscribeLocalEvent<RadioSpokeEvent>(OnRadioReceiveEvent);
        SubscribeLocalEvent<AnnouncementSpokeEvent>(OnAnnouncementSpoke);
        SubscribeLocalEvent<TelepathySpokeEvent>(OnTelepathySpoke);
    }

    private void OnInit(Entity<TtsComponent> ent, ref MapInitEvent args)
    {
        if (_prototypeManager.TryIndex(ent.Comp.RandomVoicePreferences, out var randomPreferences) && randomPreferences.Preferences.Count != 0)
        {
            var preferences = _random.Pick(randomPreferences.Preferences);
            SetVoicePreferences(ent.AsNullable(), preferences.Clone());
        }
    }

    private void OnEntitySpoke(EntityUid uid, TtsComponent component, EntitySpokeEvent args)
    {
        if (args.IsRadio)
            return;

        var speechRange = args.ObfuscatedMessage != null
            ? SharedChatSystem.WhisperMuffledRange
            : SharedChatSystem.VoiceRange * _speechAudibility.RangeMultiplier;
        HashSet<EntityUid> receivers = [];
        foreach (var receiver in Filter.Pvs(uid).Recipients)
        {
            if (receiver.AttachedEntity is { } ent && _speechAudibility.CanHear(uid, ent, speechRange, allowRoomRange: args.ObfuscatedMessage == null))
                receivers.Add(ent);
        }

        if (!TryGetEntitySpeakerData(uid, out var speakerData))
            return;

        ITtsSpokeRequest request;
        if (args.ObfuscatedMessage != null)
        {
            request = new TtsWhisperRequest()
            {
                SpeakerData = speakerData.Value,
                Text = args.Message,
                ObfuscatedText = args.ObfuscatedMessage,
                Receivers = [.. EntitiesToSessions(receivers)]
            };
        }
        else
        {
            request = new TtsSayRequest()
            {
                SpeakerData = speakerData.Value,
                Text = args.Message,
                Receivers = [.. EntitiesToSessions(receivers)]
            };
        }

        if (args.LanguageMessage is { } languageMessage)
        {
            foreach (var langRequest in SplitRequestByLanguage(request, languageMessage))
                RunTtsRequestHandle(langRequest);

            return;
        }

        RunTtsRequestHandle(request);
    }

    private void OnRadioReceiveEvent(ref RadioSpokeEvent args)
    {
        if (!TryGetEntitySpeakerData(args.Source, out var speakerData))
            return;

        var receivers = new List<RadioEventReceiver>();
        foreach (var receiver in args.Receivers)
        {
            var ev = new RadioTtsSendAttemptEvent(args.Channel);
            RaiseLocalEvent(receiver.Actor, ev);

            if (!ev.Cancelled)
                receivers.Add(receiver);
        }

        var request = new TtsRadioRequest()
        {
            SpeakerData = speakerData.Value,
            Text = args.Message,
            ChannelPrototype = args.Channel.ID + args.Frequency?.ToString(),
            Receivers = receivers
        };

        RunTtsRequestHandle(request);
    }

    private void OnAnnouncementSpoke(AnnouncementSpokeEvent args)
    {
        TtsVoicePrototype? voice = null;

        var playSound = args.PlayAudioMask.HasFlag(AudioWithTTSPlayOperation.PlayAudio);
        var playTts = args.PlayAudioMask.HasFlag(AudioWithTTSPlayOperation.PlayTTS) && TryGetVoice(out voice);

        var request = new TtsAnnouncementRequest()
        {
            AnnouncementSound = playSound ? args.AnnouncementSound : null,
            Text = playTts ? args.Message : null,
            Voice = playTts ? voice : null,
            Receivers = [.. args.Source.Recipients]
        };

        RunTtsRequestHandle(request);

        bool TryGetVoice([NotNullWhen(true)] out TtsVoicePrototype? voice)
        {
            if (_prototypeManager.TryIndex(args.SpokeVoiceId, out voice))
                return true;

            return TryGetAvailableVoice(DefaultAnnouncementVoicePreferences, out voice);
        }
    }

    private void OnTelepathySpoke(TelepathySpokeEvent args)
    {
        if (args.Receivers.Length == 0)
            return;

        if (!TryGetEntitySpeakerData(args.Source, out var speakerData))
            return;

        var request = new TtsTelepathyRequest()
        {
            SpeakerData = speakerData.Value,
            Text = args.Message,
            ChannelPrototype = args.Channel,
            Receivers = [.. EntitiesToSessions(args.Receivers)],
        };

        RunTtsRequestHandle(request);
    }
}
