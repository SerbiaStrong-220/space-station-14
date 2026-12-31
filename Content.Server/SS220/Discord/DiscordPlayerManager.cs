// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Shared.CCVar;
using Content.Shared.Players;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Discord;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.SS220.Discord;

public sealed partial class DiscordPlayerManager : IPostInjectInit, IDisposable
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IServerNetManager _netMgr = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private ITaskManager _taskManager = default!;

    internal SponsorUsers? CachedSponsorUsers => _cachedSponsorUsers;

    private ISawmill _sawmill = default!;
    private Timer? _statusRefreshTimer; // We should keep reference or else evil GC will kill our timer
    private volatile SponsorUsers? _cachedSponsorUsers;
    private readonly HttpClient _httpClient = new();

    private string _linkApiUrl = string.Empty;
    private bool _isDiscordLinkRequired = false;

    public event EventHandler<ICommonSession>? PlayerVerified;

    /// <summary>
    /// Raised after a sponsor response has been associated with the connected player.
    /// </summary>
    public event Action<ICommonSession>? SponsorInfoUpdated;

    private readonly ConcurrentDictionary<NetUserId, DiscordSponsorInfo?> _cachedSponsorInfo = new();
    private readonly HashSet<ICommonSession> _pendingSponsorUpdates = [];
    private bool _refreshingConnectedSponsors;
    private volatile bool _disposed;

    public List<SponsorTier> PriorityJoinTiers =
    [
        SponsorTier.BigShlopa,
        SponsorTier.HugeShlopa,
        SponsorTier.GoldenShlopa,
        SponsorTier.CriticalMassShlopa
    ];

    public void Initialize()
    {
        _sawmill = Logger.GetSawmill("DiscordPlayerManager");

        _netMgr.RegisterNetMessage<MsgUpdatePlayerDiscordStatus>();

        _netMgr.RegisterNetMessage<MsgDiscordLinkRequired>();
        _netMgr.RegisterNetMessage<MsgRecheckDiscordLink>(CheckDiscordLinked);
        _netMgr.RegisterNetMessage<MsgByPassDiscordCheck>(ByPassDiscordCheck);

        _cfg.OnValueChanged(CCVars220.DiscordLinkApiUrl, v => _linkApiUrl = v, true);
        _cfg.OnValueChanged(CCVars220.DiscordLinkRequired, v => _isDiscordLinkRequired = v, true);
        _cfg.OnValueChanged(CCVars220.DiscordLinkApiKey, v =>
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", v);
        },
        true);

        _statusRefreshTimer = new Timer(async _ =>
            {
                _cachedSponsorUsers = await GetSponsorUsers();
                if (!_disposed && _cachedSponsorUsers != null)
                    _taskManager.RunOnMainThread(RefreshConnectedSponsorInfo);
            },
            state: null,
            dueTime: TimeSpan.FromSeconds(_cfg.GetCVar(CCVars220.DiscordSponsorsCacheLoadDelaySeconds)),
            period: TimeSpan.FromSeconds(_cfg.GetCVar(CCVars220.DiscordSponsorsCacheRefreshIntervalSeconds))
        );
    }

    private void ByPassDiscordCheck(MsgByPassDiscordCheck msg)
    {
        var session = _playerManager.GetSessionById(msg.MsgChannel.UserId);

        PlayerVerified?.Invoke(this, session);
    }

    void IPostInjectInit.PostInject()
    {
        _playerManager.PlayerStatusChanged += PlayerManager_PlayerStatusChanged;
    }

    private async void CheckDiscordLinked(MsgRecheckDiscordLink msg)
    {
        var isLinked = await CheckUserLink(msg.MsgChannel.UserId);

        if (isLinked)
        {
            var session = _playerManager.GetSessionById(msg.MsgChannel.UserId);

            PlayerVerified?.Invoke(this, session);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _playerManager.PlayerStatusChanged -= PlayerManager_PlayerStatusChanged;
        _statusRefreshTimer?.Dispose();
        _httpClient.Dispose();
    }

    private async void PlayerManager_PlayerStatusChanged(object? sender, SessionStatusEventArgs e)
    {
        if (e.NewStatus == SessionStatus.Connected)
        {
            if (!_isDiscordLinkRequired)
            {
                PlayerVerified?.Invoke(this, e.Session);
                return;
            }

            var isLinked = await CheckUserLink(e.Session.UserId);

            if (isLinked)
            {
                PlayerVerified?.Invoke(this, e.Session);
                return;
            }

            var url = await GetUserLink(e.Session.UserId);

            var msg = new MsgDiscordLinkRequired() { AuthUrl = url };

            e.Session.Channel.SendMessage(msg);
        }

        if (e.NewStatus == SessionStatus.InGame)
        {
            await UpdateUserDiscordRolesStatus(e.Session);
        }

        if (e.NewStatus == SessionStatus.Disconnected)
        {
            _cachedSponsorInfo.TryRemove(e.Session.UserId, out _);
            if (e.Session.ContentData() is { } data)
                data.SponsorInfo = null;
        }
    }

    /// <summary>
    /// Refreshes the connected players on the same cadence as the existing sponsor cache.
    /// A sequential pass avoids a burst of simultaneous backend requests.
    /// </summary>
    private async void RefreshConnectedSponsorInfo()
    {
        if (_disposed || _refreshingConnectedSponsors)
            return;

        _refreshingConnectedSponsors = true;
        try
        {
            foreach (var session in _playerManager.Sessions.ToArray())
            {
                if (_disposed)
                    return;

                if (session.Status == SessionStatus.InGame)
                    await UpdateUserDiscordRolesStatus(session);
            }
        }
        catch (Exception exc)
        {
            _sawmill.Error(exc.Message);
        }
        finally
        {
            _refreshingConnectedSponsors = false;
        }
    }

    private async Task UpdateUserDiscordRolesStatus(ICommonSession session)
    {
        if (!_pendingSponsorUpdates.Add(session))
            return;

        try
        {
            var info = await GetSponsorInfo(session.UserId);
            if (_disposed || !session.Channel.IsConnected || session.Status != SessionStatus.InGame)
                return;

            var previous = session.ContentData()?.SponsorInfo;
            _cachedSponsorInfo[session.UserId] = info;
            if (session.ContentData() is { } contentPlayerData)
                contentPlayerData.SponsorInfo = info;

            _netMgr.ServerSendMessage(new MsgUpdatePlayerDiscordStatus { Info = info }, session.Channel);

            // State observers must also be notified on first response and revocation.
            if (previous == null || info == null || !previous.Tiers.SequenceEqual(info.Tiers))
                SponsorInfoUpdated?.Invoke(session);
        }
        finally
        {
            _pendingSponsorUpdates.Remove(session);
        }
    }

    private async Task<DiscordSponsorInfo?> GetSponsorInfo(NetUserId userId)
    {
        if (string.IsNullOrEmpty(_linkApiUrl))
        {
            return null;
        }

        try
        {
            var url = $"{_linkApiUrl}/api/userinfo/{WebUtility.UrlEncode(userId.ToString())}";
            var response = await _httpClient.GetAsync(url);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                var errorText = await response.Content.ReadAsStringAsync();

                _sawmill.Error(
                    "Failed to get player sponsor info: [{StatusCode}] {Response}",
                    response.StatusCode,
                    errorText);

                return null;
            }

            var info = await response.Content.ReadFromJsonAsync<DiscordSponsorInfo>(GetJsonSerializerOptions());
            if (info != null)
                info.Tiers = info.Tiers?.Where(tier => Enum.IsDefined(tier) && tier != SponsorTier.None)
                    .Distinct().OrderBy(tier => tier).ToArray() ?? [];

            return info;
        }
        catch (Exception exc)
        {
            _sawmill.Error(exc.Message);
        }

        return null;
    }

    public async Task<string> GetUserLink(NetUserId userId)
    {
        try
        {
            _sawmill.Debug($"Player {userId} get Discord link");

            var requestUrl = $"{_linkApiUrl}/api/linkAccount/link14/{WebUtility.UrlEncode(userId.ToString())}";
            var response = await _httpClient.PostAsync(requestUrl, content: null, CancellationToken.None);
            if (!response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();

                throw new Exception($"Failed to get user discord link. API returned bad status code: {response.StatusCode}\nResponse: {content}");
            }

            var data = await response.Content.ReadFromJsonAsync<AccountLinkResponseParameters>();
            return data!.AccountLinkUrl;
        }
        catch (Exception exc)
        {
            _sawmill.Error($"Exception on user link get. {exc}");
        }

        return string.Empty;
    }

    public async Task<bool> CheckUserLink(NetUserId userId)
    {
        try
        {
            _sawmill.Debug($"Player {userId} check Discord link");

            var requestUrl = $"{_linkApiUrl}/api/linkAccount/checkLink14/{WebUtility.UrlEncode(userId.ToString())}";

            var response = await _httpClient.GetAsync(requestUrl, CancellationToken.None);

            if (!response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();

                throw new Exception($"Failed to check user discord link. API returned bad status code: {response.StatusCode}\nResponse: {content}");
            }

            var data = await response.Content.ReadFromJsonAsync<DiscordAuthInfoResponse>();

            return data!.AccountLinked;
        }
        catch (Exception exc)
        {
            _sawmill.Error($"Exception on check user link. {exc}");
        }

        return false;
    }

    private static JsonSerializerOptions GetJsonSerializerOptions()
    {
        var opt = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        opt.Converters.Add(new JsonStringEnumConverter());

        return opt;
    }

    public async Task<PrimeListUserStatus?> GetUserPrimeListStatus(Guid userId)
    {
        if (string.IsNullOrEmpty(_linkApiUrl))
        {
            return null;
        }

        try
        {
            var url = $"{_linkApiUrl}/api/checkPrimeAccess/{userId}";

            var response = await _httpClient.GetAsync(url);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                var errorText = await response.Content.ReadAsStringAsync();

                _sawmill.Error(
                    "Failed to get user prime list status: [{StatusCode}] {Response}",
                    response.StatusCode,
                    errorText);

                return null;
            }

            return await response.Content.ReadFromJsonAsync<PrimeListUserStatus>(GetJsonSerializerOptions());
        }
        catch (Exception exc)
        {
            _sawmill.Error(exc.Message);
        }

        return null;
    }

    /// <summary>
    /// Возвращает список спонсоров проекта.
    /// </summary>
    /// <returns></returns>
    internal async Task<SponsorUsers?> GetSponsorUsers()
    {
        if (string.IsNullOrWhiteSpace(_linkApiUrl))
        {
            return null;
        }

        try
        {
            var url = $"{_linkApiUrl}/api/userinfo/sponsors";
            var response = await _httpClient.GetAsync(url);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                var errorText = await response.Content.ReadAsStringAsync();

                _sawmill.Error(
                    "Failed to get sponsor users info: [{StatusCode}] {Response}",
                    response.StatusCode,
                    errorText);

                return null;
            }

            return await response.Content.ReadFromJsonAsync<SponsorUsers>(GetJsonSerializerOptions());
        }
        catch (Exception exc)
        {
            _sawmill.Error(exc.Message);
        }

        return null;
    }

    private sealed record AccountLinkResponseParameters(string AccountLinkUrl);

    private sealed record DiscordAuthInfoResponse(bool AccountLinked);

    public async Task UpdateSponsorInfo(NetUserId userId)
    {
        var sponsorInfo = await GetSponsorInfo(userId);
        _cachedSponsorInfo[userId] = sponsorInfo;
    }

    public async Task<bool> HasPriorityJoinTierAsync(NetUserId userId)
    {
        await UpdateSponsorInfo(userId);
        return HasPriorityJoinTier(userId);
    }

    public bool HasPriorityJoinTier(NetUserId userId)
    {
        TryGetSponsorTierFromCache(userId, out var info);
        return HasPriorityJoinTier(info);
    }

    public bool HasPriorityJoinTier(DiscordSponsorInfo? info)
    {
        return info != null && info.Tiers.Any(t => PriorityJoinTiers.Contains(t));
    }

    public bool TryGetSponsorTierFromCache(NetUserId userId, [NotNullWhen(true)] out DiscordSponsorInfo? info)
    {
        return _cachedSponsorInfo.TryGetValue(userId, out info) && info != null;
    }

    public bool HaveFreeSponsorSlot()
    {
        var maxPlayers = _cfg.GetCVar(CCVars.SoftMaxPlayers);
        var maxLimitExcending = _cfg.GetCVar(CCVars220.MaxSponsorsBypass);

        var playerCount = _playerManager.Sessions.Where(s => s.Status is SessionStatus.InGame).Count();
        if (!_cfg.GetCVar(CCVars.AdminsCountForMaxPlayers))
        {
            playerCount -= _adminManager.ActiveAdmins.Count();
        }

        return playerCount < maxPlayers + maxLimitExcending;
    }
}
