// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Sponsors;

/// <summary>
/// Shared sponsor UI colors and card presentation.
/// </summary>
public static class SponsorUiStyle
{
    public const string AccentHex = "#F3CB74";
    public static readonly Color Accent = Color.FromHex(AccentHex);
    public static readonly Color WindowBackground = Color.FromHex("#1B1B1E");
    public static readonly Color Heading = Color.FromHex("#E9DAC0");
    public static readonly Color SelectedBorder = Color.FromHex("#D8B875");
    public static readonly Color MutedAccent = Color.FromHex("#887B66");
    public static readonly Color CardBackground = Color.FromHex("#383838");
    public static readonly Color CardHover = Color.FromHex("#494949");
    public static readonly Color CardPressed = Color.FromHex("#48443D");
    public static readonly Color CardBorder = Color.FromHex("#484847");
    public static readonly Color CardCaption = Color.FromHex("#29292B");
    public static readonly Color CardDimmer = Color.FromHex("#00000066");
    public static readonly Color TabBackground = Color.FromHex("#232325");
    public static readonly Color TabHover = Color.FromHex("#3F3F3E");
    public static readonly Color TabPressed = Color.FromHex("#464139");

    /// <summary>
    /// Applies the common sponsor card colors for its current interaction state.
    /// </summary>
    public static void ApplyCardStyle(StyleBoxFlat style, BaseButton.DrawModeEnum drawMode, bool pressed)
    {
        style.BackgroundColor = drawMode switch
        {
            BaseButton.DrawModeEnum.Pressed => CardPressed,
            BaseButton.DrawModeEnum.Hover => CardHover,
            _ => CardBackground,
        };
        style.BorderColor = pressed ? SelectedBorder : CardBorder;
    }
}
