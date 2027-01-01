// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Client.Lathe.UI;

public sealed partial class QueuedRecipeControl
{
    public void SetCanCancelOrder(bool canCancel)
    {
        Delete.Visible = canCancel;
    }
}
