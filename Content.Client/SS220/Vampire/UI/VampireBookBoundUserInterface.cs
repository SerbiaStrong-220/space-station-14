// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Vampire.UI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Vampire.UI;

[UsedImplicitly]
public sealed class VampireBookBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VampireBookWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<VampireBookWindow>();
        SendMessage(new VampireBookRequest());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is VampireBookDataMessage data)
        {
            _window?.UpdateBook(data.View);
        }
    }
}
