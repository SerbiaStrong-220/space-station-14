// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Materials;
using Content.Client.SS220.Lathe.UI;
using Content.Shared.Lathe;
using Content.Shared.SS220.Lathe.Events;
using Robust.Shared.Prototypes;

namespace Content.Client.Lathe.UI;

public sealed partial class LatheBoundUserInterface
{
    [Dependency] private IPrototypeManager _orderPrototypes = default!;

    private bool _requiresOrderConfirmation;
    private LatheConfirmationWindow? _confirmation;

    private void RequestRecipe(string recipe, int quantity)
    {
        if (_requiresOrderConfirmation)
            SendMessage(new LatheOrderRequestMessage(recipe, quantity));
        else
            SendMessage(new LatheQueueRecipeMessage(recipe, quantity));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not LatheOrderOfferMessage offer || _menu == null)
            return;

        _confirmation?.Dispose();
        var window = new LatheConfirmationWindow(offer, EntMan.System<LatheSystem>(),
            EntMan.System<MaterialStorageSystem>(), _orderPrototypes);
        _confirmation = window;
        window.OnConfirmed += () => SendMessage(new LatheOrderConfirmMessage(offer.Token));
        window.OnClose += () =>
        {
            if (ReferenceEquals(_confirmation, window))
                _confirmation = null;
            window.Dispose();
        };
        window.OpenCentered();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _confirmation?.Dispose();
            _confirmation = null;
        }
        base.Dispose(disposing);
    }
}
