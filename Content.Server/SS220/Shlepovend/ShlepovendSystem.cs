// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.GameTicking.Events;
using Content.Server.SS220.Discord;
using Content.Shared.UserInterface;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.SS220.Shlepovend;
using Robust.Server.Audio;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Shlepovend;

public sealed partial class ShlepovendSystem : SharedShlepovendSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DiscordPlayerManager _discord = default!;

    public override void Initialize()
    {
        base.Initialize();

        // UI
        SubscribeLocalEvent<ShlepovendComponent, AfterActivatableUIOpenEvent>(OnToggleInterface);
        SubscribeLocalEvent<ShlepovendComponent, ShlepovendPurchaseMsg>(OnPurchaseAttempt);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStart);
        _discord.SponsorInfoUpdated += OnSponsorInfoUpdated;
    }

    public override void Shutdown()
    {
        _discord.SponsorInfoUpdated -= OnSponsorInfoUpdated;
        base.Shutdown();
    }

    private void OnSponsorInfoUpdated(ICommonSession session)
    {
        SendState(session, session.AttachedEntity is { } uid ? GetJob(uid) : null);
    }

    private bool TryGetInitialTokenValue(ICommonSession player, [NotNullWhen(true)] out int? initialTokens)
    {
        initialTokens = null;

        var sponsorInfo = player.ContentData()?.SponsorInfo;
        if (sponsorInfo is null)
            return false;

        var highestAvailableTier = GetHighestTier(sponsorInfo.Tiers);
        if (highestAvailableTier == null)
            return false;

        initialTokens = highestAvailableTier.RoundstartTokens;
        return true;
    }

    private ProtoId<JobPrototype>? GetJob(EntityUid actor)
    {
        return _minds.TryGetMind(actor, out var mind, out _) && _jobs.MindTryGetJobId(mind, out var job)
            ? job
            : null;
    }

    private void SendState(ICommonSession player, ProtoId<JobPrototype>? job)
    {
        var contentPlayerData = player.ContentData();
        if (contentPlayerData == null)
            return;

        InitializeTokensIfAvailable(player, contentPlayerData);
        RaiseNetworkEvent(new ShlepovendStateMsg { Tokens = contentPlayerData.ShlepovendTokens ?? 0, Job = job }, player);
    }

    private void InitializeTokensIfAvailable(ICommonSession player, ContentPlayerData data)
    {
        if (data.ShlepovendTokens.HasValue)
            return;

        // Unverified or non-entitled sessions receive provisional zero in the UI;
        // the round's allocation is initialized only on the first confirmed entitlement.
        if (TryGetInitialTokenValue(player, out var initialTokens))
            data.ShlepovendTokens = initialTokens;
    }

    // Reset token count on round restart
    public void OnRoundStart(RoundStartingEvent args)
    {
        foreach (var playerData in _player.GetAllPlayerData())
        {
            var contentData = playerData.ContentData();
            if (contentData is null)
                continue;

            contentData.ShlepovendTokens = null;
        }
    }

    public void OnToggleInterface(Entity<ShlepovendComponent> entity, ref AfterActivatableUIOpenEvent args)
    {
        if (TryComp<ActorComponent>(args.User, out var actor) && actor.PlayerSession is { } session)
            SendState(session, GetJob(args.User));
    }

    public void OnPurchaseAttempt(Entity<ShlepovendComponent> entity, ref ShlepovendPurchaseMsg args)
    {
        // check that group exists
        if (!_prototype.TryIndex(args.GroupId, out var groupProto))
            return;

        // check that item in question is indeed in that group
        if (!groupProto.Rewards.TryGetValue(args.ItemId, out var price))
            return;

        // check if item prototype exists
        if (!_prototype.TryIndex(args.ItemId, out _))
            return;

        if (!TryComp<ActorComponent>(args.Actor, out var actorComp) || actorComp.PlayerSession is not { } session)
            return;

        // check if there is required information about the player
        if (session.ContentData() is not { } contentData)
            return;

        if (contentData.SponsorInfo is not { } sponsorInfo)
            return;

        if (!HasRequiredTier(groupProto, sponsorInfo.Tiers))
            return;

        var job = GetJob(args.Actor);
        if (!IsJobAllowed(groupProto, args.ItemId, job))
        {
            SendState(session, job);
            _popup.PopupEntity(Loc.GetString("shlepovend-job-restricted"), entity, args.Actor);
            return;
        }

        // Check if player got enough tokens left in this round
        InitializeTokensIfAvailable(session, contentData);
        if (!contentData.ShlepovendTokens.HasValue || contentData.ShlepovendTokens.Value < price)
            return;

        // Purchase finally happens
        var item = Spawn(args.ItemId, Transform(args.Actor).Coordinates);
        _hands.TryPickupAnyHand(args.Actor, item); //try put purchased item into hand

        contentData.ShlepovendTokens -= price;
        SendState(session, job);
        _audio.PlayPvs(entity.Comp.SoundVend, entity);
    }
}
