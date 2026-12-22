// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Sponsors;

public sealed class SponsorButton : Button
{
    public SponsorButton()
    {
        Text = Loc.GetString("ss220-sponsor-title");
        Label.FontColorOverride = Color.FromHex("#1B1B1E");
        OnPressed += _ => UserInterfaceManager.GetUIController<SponsorUIController>().OpenWindow();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        ModulateSelfOverride = Color.FromHex(DrawMode switch
        {
            DrawModeEnum.Hover => "#E9DAC0",
            DrawModeEnum.Pressed => "#D8B875",
            DrawModeEnum.Disabled => "#887B66",
            _ => "#F3CB74",
        });
    }
}
