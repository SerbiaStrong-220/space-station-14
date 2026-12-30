// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Banking;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Player;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Banking.UI;

[UsedImplicitly]
public sealed partial class BankConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IPlayerManager _player = default!;
    private BankConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<BankConsoleWindow>();
        _window.OnRequest += OnRequest;
        SendMessage(new BankPageRequest(BankPage.Accounts, 0));
    }

    private void OnRequest(BoundUserInterfaceMessage message)
    {
        if (message is BankOperationRequest { Operation: BankOperation.Redeem } operation &&
            _player.LocalEntity is { } actor &&
            EntMan.System<SharedHandsSystem>().TryGetActiveItem(actor, out var item))
        {
            message = new BankOperationRequest(operation.Token, operation.Operation, operation.Source,
                certificate: EntMan.GetNetEntity(item.Value));
        }

        SendMessage(message);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is BankPageMessage view)
            _window?.SetView(view);
    }
}
