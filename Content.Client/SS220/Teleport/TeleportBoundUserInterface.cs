// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Teleport.Triggers;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Teleport;

public sealed class TeleportBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();

        var window = this.CreateWindow<TeleportWindow>();
        if (EntMan.TryGetComponent<UserInterfaceTeleportTriggerComponent>(Owner, out var trigger))
            window.SetText(trigger.WindowTitle, trigger.WindowHint);

        window.TeleportButton.OnPressed += _ => SendMessage(new UserInterfaceTeleportMessage());
    }
}
