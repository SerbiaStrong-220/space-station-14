// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;

namespace Content.Server.SS220.VoiceOfGod;

[RegisterComponent]
public sealed partial class VoiceOfGodActionComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(3);

    [DataField]
    public Dictionary<string, VoiceOfGodCommand> Commands = new();

    [DataField]
    public float Range = 8f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/SS220/Effects/VoiceOfGod/invoke_general.ogg");
}
