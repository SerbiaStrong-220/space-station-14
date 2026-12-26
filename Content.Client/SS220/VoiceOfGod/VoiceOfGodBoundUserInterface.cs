// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.VoiceOfGod;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.VoiceOfGod;

public sealed class VoiceOfGodBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();

        var window = this.CreateWindow<VoiceOfGodWindow>();
        window.OnSpeak += text => SendMessage(new VoiceOfGodSpeakMessage(text));
        window.OpenCentered();
        window.FocusInput();
    }
}
