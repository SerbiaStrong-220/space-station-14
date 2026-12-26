// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Shlepovend.UI;

public sealed class ShlepovendCatalog : ScrollContainer
{
    // Spacing is part of the card margin because GridContainer swaps the separations.
    public readonly GridContainer Items = new() { Columns = 7, HSeparationOverride = 0, VSeparationOverride = 0 };

    public ShlepovendCatalog()
    {
        AddChild(Items);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        var top = -Items.Position.Y;
        foreach (ShlepovendItemButton item in Items.Children)
        {
            if (!item.Visible || item.Position.Y + item.Height <= top)
                continue;

            if (item.Position.Y >= top + size.Y)
                break;

            item.EnsureItem();
        }

        return size;
    }
}
