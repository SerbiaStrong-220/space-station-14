// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Banking;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Banking.UI;

[UsedImplicitly]
public sealed class PersonalBankBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private PersonalBankWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<PersonalBankWindow>();
        _window.OnRequest += Send;
        SendMessage(new PersonalBankRequest(0, PersonalBankAction.Refresh));
    }

    private void Send(PersonalBankRequest request)
    {
        SendMessage(request);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is PersonalBankView view)
            _window?.SetView(view);
    }
}
