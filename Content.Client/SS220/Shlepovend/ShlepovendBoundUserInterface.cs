// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.SS220.Shlepovend.UI;
using Content.Shared.SS220.Shlepovend;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Shlepovend;

public sealed class ShlepovendBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private ShlepovendWindow? _window;

    public ShlepovendBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = new ShlepovendWindow();

        _window.OnClose += Close;
        _window.OnPurchase += OnPurchase;
        _window.OpenCentered();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || _window == null)
            return;

        _window.OnClose -= Close;
        _window.OnPurchase -= OnPurchase;
        _window.Close();
        _window = null;
    }

    private void OnPurchase(ProtoId<ShlepaRewardGroupPrototype> group, EntProtoId item)
    {
        SendMessage(new ShlepovendPurchaseMsg { GroupId = group, ItemId = item });
    }
}
