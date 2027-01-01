// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Analyzers;

namespace Content.Client.SS220.Sponsors;

/// <summary>
/// Loads preview entities only when their catalog rows enter the viewport.
/// </summary>
[Virtual]
public class SponsorPreviewScroll : ScrollContainer
{
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (!VisibleInTree || size.X <= 0 || size.Y <= 0)
            return size;

        foreach (var child in Children)
            LoadVisiblePreviews(child, child.Position, size);

        return size;
    }

    private static void LoadVisiblePreviews(Control control, Vector2 position, Vector2 viewport)
    {
        if (!control.Visible || position.X + control.Width <= 0 || position.Y + control.Height <= 0 ||
            position.X >= viewport.X || position.Y >= viewport.Y)
            return;

        if (control is SponsorEntityPreview preview)
        {
            preview.EnsureItem();
            return;
        }

        foreach (var child in control.Children)
            LoadVisiblePreviews(child, position + child.Position, viewport);
    }
}
