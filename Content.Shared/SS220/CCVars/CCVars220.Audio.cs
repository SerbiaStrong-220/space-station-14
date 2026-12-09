// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Administration;
using Content.Shared.CCVar.CVarAccess;
using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>Enable budgeted room propagation and environmental reverb on this client.</summary>
    public static readonly CVarDef<bool> AcousticPropagationEnabled =
        CVarDef.Create("audio.acoustic_propagation", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Material occlusion strength for audio only; does not change speech/chat intelligibility.</summary>
    [CVarControl(AdminFlags.Server, min: 0f, max: 4f)]
    public static readonly CVarDef<float> AcousticOcclusionStrength =
        CVarDef.Create("audio.acoustic_occlusion_strength", 1f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);

    /// <summary>Server-authoritative material loss for readable local speech and local TTS recipients.</summary>
    [CVarControl(AdminFlags.Server, min: 0f, max: 4f)]
    public static readonly CVarDef<float> AcousticSpeechOcclusionStrength =
        CVarDef.Create("audio.acoustic_speech_occlusion_strength", 0.04f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);

    /// <summary>Audible range multiplier for door sounds, local TTS and local speech.</summary>
    [CVarControl(AdminFlags.Server, min: 1f, max: 4f)]
    public static readonly CVarDef<float> AcousticRangeMultiplier =
        CVarDef.Create("audio.acoustic_range_multiplier", 1.25f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);

    /// <summary>Maximum local-speech range along an open, floor-connected room route.</summary>
    [CVarControl(AdminFlags.Server, min: 0f, max: 40f)]
    public static readonly CVarDef<float> AcousticRoomSpeechRange =
        CVarDef.Create("audio.acoustic_room_speech_range", 20f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);
}
