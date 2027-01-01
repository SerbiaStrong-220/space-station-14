// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Guidebook.Controls;
using Content.Client.SS220.Guidebook.Controls;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Sheetlets;
using Content.Client.UserInterface.Controls.FancyTree;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.SS220.Guidebook;

[CommonSheetlet]
public sealed class GuidebookSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        IButtonConfig buttonCfg = sheet;

        var treeBox = new StyleBoxTexture(StyleBoxHelpers.BaseStyleBox(sheet));
        treeBox.SetContentMarginOverride(StyleBox.Margin.Horizontal, 8);
        treeBox.SetContentMarginOverride(StyleBox.Margin.Vertical, 5);

        var cardBox = new StyleBoxTexture(StyleBoxHelpers.BaseStyleBox(sheet));
        cardBox.SetContentMarginOverride(StyleBox.Margin.Horizontal, 14);
        cardBox.SetContentMarginOverride(StyleBox.Margin.Vertical, 10);

        var rules = new List<StyleRule>
        {
            E<ContainerButton>()
                .Identifier(GuidebookWindow.StyleIdentifierTreeButton)
                .Box(treeBox),

            E<ContainerButton>()
                .Identifier(GuidebookSearchResultItem.StyleIdentifierSearchResult)
                .Box(cardBox),
        };

        AddPaletteRules(rules, GuidebookWindow.StyleIdentifierTreeButton, null, buttonCfg.ButtonPalette);
        AddPaletteRules(rules, GuidebookWindow.StyleIdentifierTreeButton, TreeItem.StyleClassSelected, buttonCfg.PositiveButtonPalette);

        AddPaletteRules(rules, GuidebookSearchResultItem.StyleIdentifierSearchResult, null, buttonCfg.ButtonPalette);

        return rules.ToArray();
    }

    private static void AddPaletteRules(
        List<StyleRule> rules,
        string identifier,
        string? styleClass,
        ColorPalette palette)
    {
        rules.AddRange([
            E<ContainerButton>().Identifier(identifier).MaybeClass(styleClass).PseudoNormal().Modulate(palette.Element),
            E<ContainerButton>().Identifier(identifier).MaybeClass(styleClass).PseudoHovered().Modulate(palette.HoveredElement),
            E<ContainerButton>().Identifier(identifier).MaybeClass(styleClass).PseudoPressed().Modulate(palette.PressedElement),
            E<ContainerButton>().Identifier(identifier).MaybeClass(styleClass).PseudoDisabled().Modulate(palette.DisabledElement),
        ]);
    }
}
