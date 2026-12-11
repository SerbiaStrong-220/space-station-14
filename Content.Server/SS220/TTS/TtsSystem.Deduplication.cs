// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.TTS.Components;
using Content.Shared.SS220.TTS.Systems;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    /// <summary>
    /// Returns true if the speaker's previous spoken request of the same kind had the same text,
    /// so this repeat must not be voiced again. Does NOT update the speaker's state —
    /// call <see cref="MarkSpokenText"/> after successful delivery.
    /// </summary>
    private bool IsRepeatSpokenText(ITtsRequest request)
    {
        if (!TryGetSpeakerAndText(request, out var speaker, out var kind, out var text))
            return false;

        if (!TryComp<TtsComponent>(speaker, out var comp))
            return false;

        return comp.LastSpokenKind == kind && comp.LastSpokenText == text;
    }

    /// <summary>
    /// Marks the given text as successfully voiced for the speaker.
    /// Call this after successful <c>SendTtsMessage</c> in each handler.
    /// </summary>
    private void MarkSpokenText(ITtsRequest request)
    {
        if (!TryGetSpeakerAndText(request, out var speaker, out var kind, out var text))
            return;

        if (!TryComp<TtsComponent>(speaker, out var comp))
            return;

        comp.LastSpokenKind = kind;
        comp.LastSpokenText = text;
        Dirty(speaker, comp);
    }

    private bool TryGetSpeakerAndText(ITtsRequest request, out EntityUid speaker, out TtsKind kind, out string? text)
    {
        speaker = default;
        kind = default;
        text = null;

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
                return true;
            case TtsTelepathyRequest telepathy:
                speaker = telepathy.SpeakerData.Speaker;
                kind = TtsKind.Telepathy;
                text = telepathy.Text;
                return true;
            default:
                return false;
        }
    }
}