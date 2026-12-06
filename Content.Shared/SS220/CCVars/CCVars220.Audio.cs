// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>Enable budgeted room propagation and environmental reverb on this client.</summary>
    public static readonly CVarDef<bool> AcousticPropagationEnabled =
        CVarDef.Create("audio.acoustic_propagation", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How strongly material occlusion affects the low-pass filter.</summary>
    public static readonly CVarDef<float> AcousticOcclusionStrength =
        CVarDef.Create("audio.acoustic_occlusion_strength", 0.04f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);

    /// <summary>Audible range multiplier for door sounds, local TTS and local speech.</summary>
    public static readonly CVarDef<float> AcousticRangeMultiplier =
        CVarDef.Create("audio.acoustic_range_multiplier", 1.25f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);

    /// <summary>Maximum local-speech range along an open, floor-connected room route.</summary>
    public static readonly CVarDef<float> AcousticRoomSpeechRange =
        CVarDef.Create("audio.acoustic_room_speech_range", 20f, CVar.SERVER | CVar.REPLICATED | CVar.NOTIFY);
}
