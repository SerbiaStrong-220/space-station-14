// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Shared.CCVar;
using Content.Shared.SS220.CCVars;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client.SS220.Sponsors;

/// <summary>
/// Configures the project links consistently across sponsor interfaces.
/// </summary>
public sealed class SponsorLinks
{
    private readonly IConfigurationManager _config;
    private readonly IUriOpener _uri;
    private readonly Button _discord;
    private readonly Button _boosty;

    public SponsorLinks(IConfigurationManager config, IUriOpener uri, Button discord, Button boosty)
    {
        _config = config;
        _uri = uri;
        _discord = discord;
        _boosty = boosty;

        _discord.OnPressed += _ => OpenLink(CCVars.InfoLinksDiscord);
        _boosty.OnPressed += _ => OpenLink(CCVars220.InfoLinksBoosty);
    }

    /// <summary>
    /// Refreshes the links when the window enters the tree and listens only while it is open.
    /// </summary>
    public void Subscribe()
    {
        _config.OnValueChanged(CCVars.InfoLinksDiscord, UpdateDiscord, true);
        _config.OnValueChanged(CCVars220.InfoLinksBoosty, UpdateBoosty, true);
    }

    public void Unsubscribe()
    {
        _config.UnsubValueChanged(CCVars.InfoLinksDiscord, UpdateDiscord);
        _config.UnsubValueChanged(CCVars220.InfoLinksBoosty, UpdateBoosty);
    }

    private void UpdateDiscord(string url)
    {
        UpdateButton(_discord, url);
    }

    private void UpdateBoosty(string url)
    {
        UpdateButton(_boosty, url);
    }

    private void OpenLink(CVarDef<string> cvar)
    {
        if (TryGetLink(_config.GetCVar(cvar), out var link))
            _uri.OpenUri(link);
    }

    private static void UpdateButton(Button button, string url)
    {
        var valid = TryGetLink(url, out var link);
        button.Visible = valid;
        button.ToolTip = valid ? link?.AbsoluteUri : null;
    }

    private static bool TryGetLink(string url, [NotNullWhen(true)] out Uri? link)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out link) &&
            (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp);
    }
}
