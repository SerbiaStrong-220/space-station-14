// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.SS220.TTS.Systems;

namespace Content.Server.SS220.TTS;

public partial class TtsSystem
{
    private readonly Dictionary<EntityUid, (TtsKind Kind, string Text)> _lastSpokenTexts = new();

    /// <summary>
    /// Returns true if the speaker's previous spoken request of the same kind had the same text,
    /// so this repeat must not be voiced again. Updates the speaker's state otherwise.
    /// </summary>
    private bool IsRepeatSpokenText(ITtsRequest request)
    {
        EntityUid speaker;
        TtsKind kind;
        string? text;

        switch (request)
        {
            case TtsSayRequest say:
                speaker = say.SpeakerData.Speaker;
                kind = TtsKind.Say;
                text = say.Text;
                break;
            case TtsWhisperRequest whisper:
                speaker = whisper.SpeakerData.Speaker;
                kind = TtsKind.Whisper;
                text = whisper.Text;
                break;
            case TtsRadioRequest radio:
                speaker = radio.SpeakerData.Speaker;
                kind = TtsKind.Radio;
                text = radio.Text;
                break;
            case TtsTelepathyRequest telepathy:
                speaker = telepathy.SpeakerData.Speaker;
                kind = TtsKind.Telepathy;
                text = telepathy.Text;
                break;
            default:
                return false;
        }

        if (text == null)
            return false;

        if (_lastSpokenTexts.TryGetValue(speaker, out var last) && last.Kind == kind && last.Text == text)
            return true;

        _lastSpokenTexts[speaker] = (kind, text);
        return false;
    }

    public void ClearLastSpokenTexts()
    {
        _lastSpokenTexts.Clear();
    }
}