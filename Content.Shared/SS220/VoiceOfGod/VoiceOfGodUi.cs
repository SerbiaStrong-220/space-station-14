// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.VoiceOfGod;

public sealed partial class VoiceOfGodActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public enum VoiceOfGodUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VoiceOfGodSpeakMessage(string text) : BoundUserInterfaceMessage
{
    public const int MaxLength = 200;

    public readonly string Text = text;
}
