// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.SS220.Discord;
using Robust.Client.State;
using Robust.Shared.Network;

namespace Content.Client.SS220.Discord;

public sealed partial class DiscordPlayerInfoManager
{
    [Dependency] private IClientNetManager _netMgr = default!;
    [Dependency] private IStateManager _stateManager = default!;

    private DiscordSponsorInfo? _info;
    private bool _receivedSponsorStatus;

    public event Action? SponsorStatusChanged;

    public string AuthUrl { get; private set; } = string.Empty;

    public void Initialize()
    {
        _netMgr.RegisterNetMessage<MsgUpdatePlayerDiscordStatus>(UpdateSponsorStatus);
        _netMgr.RegisterNetMessage<MsgDiscordLinkRequired>(OnDiscordLinkRequired);
        _netMgr.RegisterNetMessage<MsgRecheckDiscordLink>();

        _netMgr.RegisterNetMessage<MsgByPassDiscordCheck>();
        _netMgr.Disconnect += OnDisconnected;
    }

    private void UpdateSponsorStatus(MsgUpdatePlayerDiscordStatus message)
    {
        var unchanged = _receivedSponsorStatus && ((_info == null && message.Info == null) ||
            (_info != null && message.Info != null && _info.Tiers.SequenceEqual(message.Info.Tiers)));
        _info = message.Info;
        _receivedSponsorStatus = true;

        if (!unchanged)
            SponsorStatusChanged?.Invoke();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        _info = null;
        _receivedSponsorStatus = false;
        SponsorStatusChanged?.Invoke();
    }

    /// <summary>
    /// Returns the localized Roman numeral for a subscription tier.
    /// </summary>
    /// <returns>The numeral, or <see langword="null"/> for a role without a subscription tier.</returns>
    public static string? GetTierNumeral(SponsorTier? tier)
    {
        return tier switch
        {
            SponsorTier.Shlopa => Loc.GetString("ss220-sponsor-tier-shlopa"),
            SponsorTier.BigShlopa => Loc.GetString("ss220-sponsor-tier-big"),
            SponsorTier.HugeShlopa => Loc.GetString("ss220-sponsor-tier-huge"),
            SponsorTier.GoldenShlopa => Loc.GetString("ss220-sponsor-tier-golden"),
            SponsorTier.CriticalMassShlopa => Loc.GetString("ss220-sponsor-tier-critical"),
            _ => null,
        };
    }

    /// <summary>
    /// Returns whether the server has responded. A null result means the status is unavailable.
    /// </summary>
    public bool TryGetSponsorStatusResponse(out DiscordSponsorInfo? info)
    {
        info = _info;
        return _receivedSponsorStatus;
    }

    public SponsorTier[] GetSponsorTier()
    {
        return _info?.Tiers ?? [];
    }

    private void OnDiscordLinkRequired(MsgDiscordLinkRequired msg)
    {
        if (_stateManager.CurrentState is DiscordLinkRequiredState)
            return;

        AuthUrl = msg.AuthUrl;
        _stateManager.RequestStateChange<DiscordLinkRequiredState>();
    }

    public void ByPassCheck()
    {
        _netMgr.ClientSendMessage(new MsgByPassDiscordCheck());
    }
}
