// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Sponsors;

public sealed class GhostThemeScroll : ScrollContainer
{
    private GhostThemeCard? _target;

    /// <summary>
    /// Scrolls to the card once the catalog has laid out its rows.
    /// </summary>
    public void Reveal(GhostThemeCard card)
    {
        _target = card;
        InvalidateArrange();
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (_target is not { } card || finalSize.Y <= 0)
            return size;

        _target = null;
        if (card.Parent == null)
            return size;

        // Only the completed wrap layout knows which row contains the card.
        var previous = VScroll;
        VScroll = card.Position.Y + (card.Height - finalSize.Y) / 2;
        return previous == VScroll ? size : base.ArrangeOverride(finalSize);
    }
}
