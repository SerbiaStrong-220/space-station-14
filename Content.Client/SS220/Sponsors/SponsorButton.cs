// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Sponsors;

public sealed class SponsorButton : Button
{
    public SponsorButton()
    {
        Text = Loc.GetString("ss220-sponsor-title");
        Label.FontColorOverride = SponsorUiStyle.WindowBackground;
        OnPressed += _ => UserInterfaceManager.GetUIController<SponsorUIController>().OpenWindow();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        ModulateSelfOverride = DrawMode switch
        {
            DrawModeEnum.Hover => SponsorUiStyle.Heading,
            DrawModeEnum.Pressed => SponsorUiStyle.SelectedBorder,
            DrawModeEnum.Disabled => SponsorUiStyle.MutedAccent,
            _ => SponsorUiStyle.Accent,
        };
    }
}
