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
    private readonly ConcurrentDictionary<ICommonSession, byte> _pendingSponsorUpdates = new();
    private int _refreshingConnectedSponsors;
    // Main-thread-owned verification leases. No extra backend polling is introduced.
    private readonly Dictionary<ICommonSession, CancellationTokenSource> _sponsorVerificationLeases = [];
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
                try
                {
                    if (_disposed)
                        return;

                    var users = await GetSponsorUsers();
                    if (_disposed)
                        return;

                    _cachedSponsorUsers = users;

                    // The online-player endpoint can remain available when the bulk cache fails.
                    if (!string.IsNullOrWhiteSpace(_linkApiUrl))
                        _taskManager.RunOnMainThread(RefreshConnectedSponsorInfo);
                }
                catch (Exception exc)
                {
                    if (!_disposed)
                        _sawmill.Error(exc.Message);
                }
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
        foreach (var lease in _sponsorVerificationLeases.Values)
        {
            lease.Cancel();
            lease.Dispose();
        }

        _sponsorVerificationLeases.Clear();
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
            CancelSponsorVerificationLease(e.Session);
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
        if (_disposed || Interlocked.Exchange(ref _refreshingConnectedSponsors, 1) != 0)
            return;

        // Invoked through ITaskManager on the simulation thread. Await preserves its
        // RobustSynchronizationContext; overlapping timer callbacks are rejected above.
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
            Volatile.Write(ref _refreshingConnectedSponsors, 0);
        }
    }

    private async Task UpdateUserDiscordRolesStatus(ICommonSession session)
    {
        if (_disposed || !_pendingSponsorUpdates.TryAdd(session, 0))
            return;

        try
        {
            var (verified, info) = await GetSponsorInfo(session.UserId);
            if (_disposed)
                return;

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _taskManager.RunOnMainThread(() =>
            {
                try
                {
                    ApplyUserDiscordRolesStatus(session, verified, info);
                    completion.SetResult();
                }
                catch (Exception exc)
                {
                    completion.SetException(exc);
                }
            });
            await completion.Task;
        }
        catch (Exception exc)
        {
            if (!_disposed)
                _sawmill.Error(exc.Message);
        }
        finally
        {
            _pendingSponsorUpdates.TryRemove(session, out _);
        }
    }

    private void ApplyUserDiscordRolesStatus(ICommonSession session, bool verified, DiscordSponsorInfo? info)
    {
        if (_disposed || !session.Channel.IsConnected || session.Status != SessionStatus.InGame)
            return;

        if (verified)
        {
            RenewSponsorVerificationLease(session);
        }
        else if (_sponsorVerificationLeases.ContainsKey(session))
        {
            // An unverified response never removes or extends the last verified entitlement.
            // Expiration is handled independently of network replies.
            return;
        }

        PublishSponsorInfo(session, info);
    }

    private void RenewSponsorVerificationLease(ICommonSession session)
    {
        CancelSponsorVerificationLease(session);
        var lease = new CancellationTokenSource();
        _sponsorVerificationLeases[session] = lease;

        // Two existing refresh intervals, normally eight hours: one failed refresh
        // does not revoke a subscription, but stale access cannot persist indefinitely.
        var interval = _cfg.GetCVar(CCVars220.DiscordSponsorsCacheRefreshIntervalSeconds);
        var grace = TimeSpan.FromSeconds(Math.Max(1f, interval) * 2f);
        Robust.Shared.Timing.Timer.Spawn(grace, () => ExpireSponsorVerification(session, lease), lease.Token);
    }

    private void CancelSponsorVerificationLease(ICommonSession session)
    {
        if (!_sponsorVerificationLeases.Remove(session, out var lease))
            return;

        lease.Cancel();
        lease.Dispose();
    }

    private void ExpireSponsorVerification(ICommonSession session, CancellationTokenSource lease)
    {
        if (!_sponsorVerificationLeases.TryGetValue(session, out var current) || current != lease)
            return;

        CancelSponsorVerificationLease(session);
        if (_disposed || !session.Channel.IsConnected || session.Status != SessionStatus.InGame)
            return;

        PublishSponsorInfo(session, null);
    }

    private void PublishSponsorInfo(ICommonSession session, DiscordSponsorInfo? info)
    {
        _cachedSponsorInfo[session.UserId] = info;
        if (session.ContentData() is { } contentData)
            contentData.SponsorInfo = info;

        _netMgr.ServerSendMessage(new MsgUpdatePlayerDiscordStatus { Info = info }, session.Channel);

        // Observers revalidate the current preference even when the roles have not changed.
        SponsorInfoUpdated?.Invoke(session);
    }

    private async Task<(bool Verified, DiscordSponsorInfo? Info)> GetSponsorInfo(NetUserId userId)
    {
        if (string.IsNullOrEmpty(_linkApiUrl))
            return (false, null);

        try
        {
            var url = $"{_linkApiUrl}/api/userinfo/{WebUtility.UrlEncode(userId.ToString())}";
            using var response = await _httpClient.GetAsync(url);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // These statuses describe backend credentials, not an authoritative user role list.
                _sawmill.Error("Sponsor API authentication was rejected; verified roles will expire at their lease deadline.");
                return (false, null);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                var errorText = await response.Content.ReadAsStringAsync();
                _sawmill.Error(
                    "Failed to get player sponsor info: [{StatusCode}] {Response}",
                    response.StatusCode,
                    errorText);
                return (false, null);
            }

            // The endpoint must explicitly supply the roles array; a default-initialized DTO
            // would turn an unknown schema into a successful revocation.
            var result = await response.Content.ReadFromJsonAsync<SponsorInfoResponse>(GetJsonSerializerOptions());
            if (result?.Tiers is not { } tiers || tiers.Any(tier => !Enum.IsDefined(tier)))
                return (false, null);

            var info = new DiscordSponsorInfo
            {
                Tiers = tiers.Where(tier => tier != SponsorTier.None).Distinct().OrderBy(tier => tier).ToArray(),
            };
            return (true, info);
        }
        catch (Exception exc)
        {
            if (!_disposed)
                _sawmill.Error(exc.Message);
        }

        return (false, null);
    }

    private sealed class SponsorInfoResponse
    {
        [JsonRequired]
        public SponsorTier[]? Tiers { get; set; }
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
        var (_, sponsorInfo) = await GetSponsorInfo(userId);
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
