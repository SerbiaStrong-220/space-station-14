// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Client.SS220.Sponsors;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Shlepovend.UI;

public sealed class ShlepovendCatalog : SponsorPreviewScroll
{
    // Spacing is part of the card margin because GridContainer swaps the separations.
    public readonly GridContainer Items = new() { Columns = 7, HSeparationOverride = 0, VSeparationOverride = 0 };

    public ShlepovendCatalog()
    {
        AddChild(Items);
    }
}
