// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Teleport.Triggers;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.QuantumPad;

public sealed class QuantumPadBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();

        var window = this.CreateWindow<QuantumPadWindow>();
        window.TeleportButton.OnPressed += _ => SendMessage(new UserInterfaceTeleportMessage());
    }
}
