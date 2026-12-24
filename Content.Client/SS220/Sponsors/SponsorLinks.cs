// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.CCVar;
using Content.Shared.SS220.CCVars;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.SS220.Sponsors;

/// <summary>
/// Configures the project links consistently across sponsor interfaces.
/// </summary>
public static class SponsorLinks
{
    public static void Configure(IConfigurationManager config, IUriOpener uri, Button discord, Button boosty)
    {
        ConfigureButton(discord, uri, config.GetCVar(CCVars.InfoLinksDiscord));
        ConfigureButton(boosty, uri, config.GetCVar(CCVars220.InfoLinksBoosty));
    }

    private static void ConfigureButton(Button button, IUriOpener uri, string url)
    {
        button.Visible = Uri.TryCreate(url, UriKind.Absolute, out var link) &&
            (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp);
        if (!button.Visible || link == null)
            return;

        button.ToolTip = link.AbsoluteUri;
        button.OnPressed += _ => uri.OpenUri(link);
    }
}
