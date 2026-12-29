// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.CrewManifest;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.CrewManifest.UI;

/// <summary>
///     Draws the synthetics section of the crew manifest.
/// </summary>
public sealed partial class CrewManifestSiliconSection : BoxContainer
{
    public CrewManifestSiliconSection(
        IPrototypeManager prototypeManager,
        SpriteSystem spriteSystem,
        SyntheticManifestEntry[] entries)
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        AddChild(new Label()
        {
            StyleClasses = { "LabelBig" },
            Text = Loc.GetString("department-Silicon")
        });

        var gridContainer = new GridContainer()
        {
            HorizontalExpand = true,
            Columns = 2
        };

        AddChild(gridContainer);

        foreach (var entry in entries)
        {
            var row = new CrewManifestSiliconRow(prototypeManager, spriteSystem, entry);
            row.AddToGrid(gridContainer);
        }
    }
}

