// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>Enable budgeted room propagation and environmental reverb on this client.</summary>
    public static readonly CVarDef<bool> AcousticPropagationEnabled =
        CVarDef.Create("audio.acoustic_propagation", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
