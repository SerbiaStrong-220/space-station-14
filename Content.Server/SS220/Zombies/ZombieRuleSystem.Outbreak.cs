// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Managers;
using Content.Server.GameTicking.Events;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.SS220.Zombies;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Rules;

public sealed partial class ZombieRuleSystem
{
    [Dependency] private IBanManager _outbreakBans = default!;
    [Dependency] private GhostRoleSystem _outbreakGhosts = default!;
    [Dependency] private TurfSystem _outbreakTurf = default!;
    [Dependency] private SharedContainerSystem _outbreakContainers = default!;
    [Dependency] private SharedMapSystem _outbreakMap = default!;
    [Dependency] private SharedTransformSystem _outbreakTransform = default!;
    [Dependency] private SharedInteractionSystem _outbreakInteraction = default!;

    private static readonly EntProtoId ProgressionRulePrototype = "ZombieOutbreakProgressionRule";
    private static readonly EntProtoId ReinforcementOfferPrototype = "ZombieOutbreakReinforcementOffer";
    private static readonly EntProtoId ReinforcementBodyPrototype = "MobHuman";
    private static readonly TimeSpan ReinforcementStart = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan ReinforcementInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ReinforcementLifetime = TimeSpan.FromMinutes(2);
    private static readonly Vector2i[] ReinforcementOffsets = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), Vector2i.Zero];
    private const int ReinforcementLimit = 2;
    private const int PlayersPerActiveZombie = 20;

    private EntityUid? _progressionRule;
    private TimeSpan _nextOutbreakCheck;
    private TimeSpan _nextReinforcementOffer;
    private int _announcedProgress;
    private int _reinforcementOffers;
    private EntityUid? _reinforcementOffer;

    private void InitializeOutbreakProgression()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnOutbreakReset);
        SubscribeLocalEvent<ZombieOutbreakProgressionRuleComponent, GameRuleEndedEvent>(OnProgressionEnded);
        SubscribeLocalEvent<ZombieOutbreakProgressionRuleComponent, ComponentShutdown>(OnProgressionShutdown);
        SubscribeLocalEvent<ZombieOutbreakReinforcementComponent, TakeGhostRoleEvent>(OnTakeReinforcement);
    }

    private void OnOutbreakReset(RoundRestartCleanupEvent args)
    {
        ClearReinforcementOffer();
        _progressionRule = null;
        _nextOutbreakCheck = TimeSpan.Zero;
        _nextReinforcementOffer = TimeSpan.Zero;
        _announcedProgress = 0;
        _reinforcementOffers = 0;
    }

    private void StartOutbreakProgression(ZombieRuleComponent source)
    {
        if (_progressionRule is { } existing && !TerminatingOrDeleted(existing) &&
            GameTicker.IsGameRuleActive(existing))
            return;

        // StationEvent ends after one second. Keep one independent round-wide progression rule,
        // without repeating selection or changing the scheduler's event duration.
        var uid = GameTicker.AddGameRule(ProgressionRulePrototype.Id);
        var progression = Comp<ZombieOutbreakProgressionRuleComponent>(uid);
        progression.EndCheckDelay = source.EndCheckDelay > TimeSpan.Zero ? source.EndCheckDelay : TimeSpan.FromSeconds(30);
        progression.ZombieShuttleCallPercentage = source.ZombieShuttleCallPercentage;
        progression.ReinforcementsEnabled = source.ReinforcementsEnabled;
        _progressionRule = uid;
        _nextOutbreakCheck = _timing.CurTime + progression.EndCheckDelay;
        if (!GameTicker.StartGameRule(uid))
        {
            _progressionRule = null;
            GameTicker.EndGameRule(uid);
        }
    }

    private void OnProgressionEnded(Entity<ZombieOutbreakProgressionRuleComponent> ent, ref GameRuleEndedEvent args)
    {
        StopOutbreakProgression(ent.Owner);
    }

    private void OnProgressionShutdown(Entity<ZombieOutbreakProgressionRuleComponent> ent, ref ComponentShutdown args)
    {
        StopOutbreakProgression(ent.Owner);
    }

    private void StopOutbreakProgression(EntityUid uid)
    {
        if (_progressionRule != uid)
            return;

        _progressionRule = null;
        ClearReinforcementOffer();
    }

    private void UpdateOutbreakProgression()
    {
        if (_progressionRule is not { } uid)
            return;

        if (GameTicker.RunLevel != GameRunLevel.InRound)
        {
            ClearReinforcementOffer();
            return;
        }

        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) || !GameTicker.IsGameRuleActive(uid))
        {
            StopOutbreakProgression(uid);
            return;
        }

        if (_timing.CurTime < _nextOutbreakCheck || !TryComp<ZombieOutbreakProgressionRuleComponent>(uid, out var progression))
            return;

        CheckOutbreakProgression(uid, progression);
    }

    /// <summary>
    /// A snapshot of player-owned humanoid minds. A disconnected player still owns their body,
    /// whereas an abandoned body or an NPC without a player-owned mind is not a participant.
    /// </summary>
    internal sealed class OutbreakPopulation
    {
        public readonly List<EntityUid> Healthy = new();
        public readonly List<EntityUid> StationZombies = new();
        public int Zombies;
        public int DeadZombies;
        public int LivingZombieBodies;
        public int StationHealthy;
        public int ActiveStationZombies;

        public float StationFraction => Fraction(StationZombies.Count, StationHealthy);
        /// <summary>Current mind-owned zombie bodies, including dead bodies; not an infection history.</summary>
        public float SnapshotFractionIncludingDead => Fraction(Zombies + DeadZombies, Healthy.Count);

        /// <summary>Native termination still counts living zombie bodies without a player mind.</summary>
        public bool ShouldEndRound => Healthy.Count == 0 && LivingZombieBodies > 0;

        private static float Fraction(int zombies, int healthy)
            => zombies + healthy == 0 ? 0 : zombies / (float) (zombies + healthy);
    }

    /// <summary>
    /// Count both sides under identical living, mind-ownership and station-grid constraints.
    /// The all-world snapshot preserves living escapees for the final round-end condition.
    /// </summary>
    internal OutbreakPopulation GetOutbreakPopulation()
    {
        var result = new OutbreakPopulation();
        var stationGrids = new HashSet<EntityUid>();
        foreach (var station in _station.GetStationsSet())
        {
            if (_station.GetLargestGrid(station) is { } grid)
                stationGrids.Add(grid);
        }

        // The native round-end check includes all living humanoid zombies, even if a player left
        // their body. Keep that count separate from the fair, player-owned population ratios.
        var livingZombies = EntityQueryEnumerator<ZombieComponent, HumanoidProfileComponent, MobStateComponent, TransformComponent>();
        while (livingZombies.MoveNext(out var zombieUid, out _, out _, out var zombieMob, out var zombieXform))
        {
            if (zombieMob.CurrentState is not (MobState.Alive or MobState.Critical))
                continue;

            if (zombieXform.MapID == MapId.Nullspace || TerminatingOrDeleted(zombieUid) ||
                EntityManager.IsQueuedForDeletion(zombieUid))
                continue;

            result.LivingZombieBodies++;
        }

        var seen = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<HumanoidProfileComponent, MindContainerComponent, MobStateComponent, TransformComponent>();
        var zombieQuery = GetEntityQuery<ZombieComponent>();
        while (query.MoveNext(out var uid, out _, out var container, out var mob, out var xform))
        {
            if (xform.MapID == MapId.Nullspace || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (!_mindSystem.TryGetMind(uid, out var mindId, out var mind, container))
                continue;

            if (mind.OwnedEntity != uid || mind.UserId is not { } userId || !seen.Add(mindId))
                continue;

            var zombie = zombieQuery.HasComponent(uid);
            if (mob.CurrentState == MobState.Dead)
            {
                // The round-end snapshot includes dead zombie minds, but live progress does not.
                if (zombie)
                    result.DeadZombies++;
                continue;
            }

            if (mob.CurrentState is not (MobState.Alive or MobState.Critical))
                continue;

            var onStation = xform.GridUid is { } stationGrid && stationGrids.Contains(stationGrid);
            if (zombie)
            {
                result.Zombies++;
                if (!onStation)
                    continue;

                result.StationZombies.Add(uid);
                if (_mobState.IsAlive(uid, mob) && _player.TryGetSessionById(userId, out var session) &&
                    session.Status == SessionStatus.InGame && session.AttachedEntity == uid)
                    result.ActiveStationZombies++;
            }
            else
            {
                result.Healthy.Add(uid);
                if (onStation)
                    result.StationHealthy++;
            }
        }

        return result;
    }

    /// <summary>
    /// Returns only the highest newly crossed milestone, marking all lower milestones as crossed.
    /// This avoids announcement spam when many players are infected in a single check interval.
    /// </summary>
    internal static int AdvanceProgress(float fraction, ref int announced)
    {
        var reached = fraction >= 0.7f ? 70 : fraction >= 0.5f ? 50 : fraction >= 0.25f ? 25 : 0;
        if (reached <= announced)
            return 0;

        announced = reached;
        return reached;
    }

    private void CheckOutbreakProgression(EntityUid rule, ZombieOutbreakProgressionRuleComponent component)
    {
        // Multiple simultaneous zombie sources share one round-wide scan and milestone state.
        _nextOutbreakCheck = _timing.CurTime + component.EndCheckDelay;
        var population = GetOutbreakPopulation();
        if (population.Healthy.Count == 1)
            _popup.PopupEntity(Loc.GetString("zombie-alone"), population.Healthy[0], population.Healthy[0]);

        var call = population.StationFraction >= component.ZombieShuttleCallPercentage &&
                   population.StationZombies.Count != 0 && !_roundEnd.IsRoundEndRequested();
        var milestone = AdvanceProgress(population.StationFraction, ref _announcedProgress);
        if (milestone != 0)
        {
            var key = milestone switch
            {
                25 => "ss220-zombie-outbreak-progress-25",
                50 => "ss220-zombie-outbreak-progress-50",
                _ => call ? "zombie-shuttle-call" : "ss220-zombie-outbreak-progress-70",
            };
            foreach (var station in _station.GetStations())
            {
                _chat.DispatchStationAnnouncement(station, Loc.GetString(key), colorOverride: Color.Crimson);
            }
        }

        if (call)
        {
            // A recalled shuttle may be called again after the 70% milestone was already announced.
            if (milestone != 70)
            {
                foreach (var station in _station.GetStations())
                {
                    _chat.DispatchStationAnnouncement(station, Loc.GetString("zombie-shuttle-call"), colorOverride: Color.Crimson);
                }
            }

            _roundEnd.RequestRoundEnd(checkCooldown: false);
        }

        if (population.ShouldEndRound)
        {
            ClearReinforcementOffer();
            _roundEnd.EndRound();
            return;
        }

        UpdateReinforcementOffer(rule, component, population);
    }

    /// <summary>
    /// The active-zombie floor scales with connected in-round players, including ghosts.
    /// A remaining living zombie mind is mandatory even if its player is temporarily disconnected.
    /// </summary>
    internal static bool NeedsReinforcement(int online, OutbreakPopulation population)
        => online >= PlayersPerActiveZombie && population.StationZombies.Count > 0 &&
           population.StationHealthy > 0 && population.ActiveStationZombies < online / PlayersPerActiveZombie;

    private bool CanOfferReinforcement(EntityUid rule, ZombieOutbreakProgressionRuleComponent component, OutbreakPopulation population)
    {
        if (!component.ReinforcementsEnabled || GameTicker.RunLevel != GameRunLevel.InRound ||
            !GameTicker.IsGameRuleActive(rule) || _roundEnd.IsRoundEndRequested() ||
            GameTicker.RoundDuration() < ReinforcementStart ||
            population.StationFraction >= component.ZombieShuttleCallPercentage)
            return false;

        var online = 0;
        foreach (var session in _player.Sessions)
        {
            if (session.Status == SessionStatus.InGame)
                online++;
        }

        return NeedsReinforcement(online, population);
    }

    private bool IsEligibleReinforcementGhost(ICommonSession player)
    {
        if (player.Status != SessionStatus.InGame || player.ContentData() == null)
            return false;

        if (player.AttachedEntity is not { } entity || !TryComp<GhostComponent>(entity, out var ghost))
            return false;

        if (ghost.CanReturnToBody || ghost.CanGhostInteract)
            return false;

        if (!_mindSystem.TryGetMind(player, out _, out var mind) || mind.UserId != player.UserId)
            return false;

        if (mind.OwnedEntity != entity || mind.IsVisitingEntity)
            return false;

        if (_outbreakBans.GetJobBans(player.UserId) is { } jobs && (jobs.Contains("GhostRole") || jobs.Contains("Zombie")))
            return false;

        List<ProtoId<AntagPrototype>> antags = ["Zombie"];
        if (_outbreakBans.IsRoleBanned(player, antags))
            return false;

        var allowed = new IsRoleAllowedEvent(player, null, antags);
        RaiseLocalEvent(ref allowed);
        return !allowed.Cancelled;
    }

    private bool HasEligibleReinforcementGhost()
    {
        foreach (var session in _player.Sessions)
        {
            if (IsEligibleReinforcementGhost(session))
                return true;
        }

        return false;
    }

    private void UpdateReinforcementOffer(EntityUid rule, ZombieOutbreakProgressionRuleComponent component, OutbreakPopulation population)
    {
        var eligible = CanOfferReinforcement(rule, component, population);
        if (_reinforcementOffer is { } existing && !TerminatingOrDeleted(existing) && !EntityManager.IsQueuedForDeletion(existing))
        {
            if (TryComp<ZombieOutbreakReinforcementComponent>(existing, out var offer) &&
                offer.Rule is { } owner && TryComp<ZombieOutbreakProgressionRuleComponent>(owner, out var ownerRule) &&
                CanOfferReinforcement(owner, ownerRule, population) && _timing.CurTime < offer.ExpiresAt)
                return;

            ClearReinforcementOffer();
        }

        if (!eligible || _reinforcementOffers >= ReinforcementLimit || _timing.CurTime < _nextReinforcementOffer)
            return;

        if (!HasEligibleReinforcementGhost() || !TryFindReinforcementPosition(population, null, out var position))
            return;

        var uid = Spawn(ReinforcementOfferPrototype, position);
        var state = Comp<ZombieOutbreakReinforcementComponent>(uid);
        state.Rule = rule;
        state.ExpiresAt = _timing.CurTime + ReinforcementLifetime;
        _reinforcementOffer = uid;
        _reinforcementOffers++;
        _nextReinforcementOffer = _timing.CurTime + ReinforcementInterval;
    }

    private void ClearReinforcementOffer()
    {
        if (_reinforcementOffer is { } uid && !TerminatingOrDeleted(uid))
        {
            if (TryComp<GhostRoleComponent>(uid, out var role))
                _outbreakGhosts.UnregisterGhostRole((uid, role));

            QueueDel(uid);
        }

        _reinforcementOffer = null;
    }

    private bool TryFindReinforcementPosition(OutbreakPopulation population, EntityUid? requiredGrid, out EntityCoordinates position)
    {
        position = EntityCoordinates.Invalid;
        foreach (var uid in population.StationZombies)
        {
            var xform = Transform(uid);
            if (_outbreakContainers.IsEntityOrParentInContainer(uid) || xform.GridUid is not { } grid)
                continue;

            if (requiredGrid is { } targetGrid && grid != targetGrid)
                continue;

            if (TerminatingOrDeleted(grid) || EntityManager.IsQueuedForDeletion(grid) ||
                !TryComp<MapGridComponent>(grid, out var gridComp))
                continue;

            if (!_outbreakMap.TryGetTileRef(grid, gridComp, xform.Coordinates, out var sourceTile))
                continue;

            var origin = _outbreakTransform.GetMapCoordinates(uid, xform);
            // Compare cardinal neighbors on the same grid and reject passage through walls,
            // directional windows or closed airlocks before placing the offer or claiming it.
            foreach (var offset in ReinforcementOffsets)
            {
                if (!_outbreakMap.TryGetTileRef(grid, gridComp, sourceTile.GridIndices + offset, out var tile))
                    continue;

                if (_outbreakTurf.IsSpace(tile) || _outbreakTurf.IsTileBlocked(tile, CollisionGroup.MobMask))
                    continue;

                var center = _outbreakTurf.GetTileCenter(tile);
                var destination = _outbreakTransform.ToMapCoordinates(center);
                if (!_outbreakInteraction.InRangeUnobstructed(origin, destination, gridComp.TileSize * 2f,
                        CollisionGroup.MobMask, predicate: entity => entity == uid))
                    continue;

                position = center;
                return true;
            }
        }

        return false;
    }

    private void OnTakeReinforcement(Entity<ZombieOutbreakReinforcementComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (args.TookRole || ent.Comp.Claimed || _reinforcementOffer != ent.Owner)
            return;

        if (_timing.CurTime >= ent.Comp.ExpiresAt || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        if (ent.Comp.Rule is not { } rule || _progressionRule != rule ||
            !TryComp<ZombieOutbreakProgressionRuleComponent>(rule, out var component))
            return;

        if (!TryComp<GhostRoleComponent>(ent, out var role) || !IsEligibleReinforcementGhost(args.Player))
            return;

        var population = GetOutbreakPopulation();
        var markerGrid = Transform(ent).GridUid;
        if (!CanOfferReinforcement(rule, component, population) || markerGrid == null ||
            !TryFindReinforcementPosition(population, markerGrid, out var position))
        {
            ClearReinforcementOffer();
            return;
        }

        ent.Comp.Claimed = true;
        var body = Spawn(ReinforcementBodyPrototype, position);
        _zombie.ZombifyEntity(body);
        if (!HasComp<ZombieComponent>(body))
        {
            QueueDel(body);
            ClearReinforcementOffer();
            return;
        }

        // Zombification creates a normal takeover role for a mindless body. This body already has
        // a validated claimant, so remove that temporary role before mind transfer. The ordinary
        // zombie OnMindAdded handler grants MindRoleZombie once; do not grant it a second time.
        RemComp<GhostRoleComponent>(body);
        RemComp<GhostTakeoverAvailableComponent>(body);
        role.MindRoles.Clear();
        _outbreakGhosts.GhostRoleInternalCreateMindAndTransfer(args.Player, ent, body, role);
        args.TookRole = true;
        ClearReinforcementOffer();
    }
}
