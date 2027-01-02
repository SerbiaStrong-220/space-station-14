// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Network;

namespace Content.Server.SS220.TTS.Components;

[RegisterComponent]
[Access(typeof(TtsSystem))]
public sealed partial class TtsSpokenStateComponent : Component
{
    public TtsKind Kind;
    public string? Text;
    public string? Channel;
    public TimeSpan LastSpokenAt;
    public int Generation;
    public HashSet<NetUserId> SpokenTo = [];
}
