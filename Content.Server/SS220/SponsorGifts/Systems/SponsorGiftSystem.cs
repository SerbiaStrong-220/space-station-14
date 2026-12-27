// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Server.SS220.StationRandomSpawn.Systems;
using Content.Server.SS220.SponsorGifts.Components;
using Content.Shared.Item;
using Content.Shared.Prototypes;
using Content.Shared.Random.Helpers;
using Content.Shared.SS220.Discord;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Shlepovend;
using Content.Shared.SS220.SingleUsePackage.Components;
using Content.Shared.SS220.SingleUsePackage.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.SponsorGifts.Systems;

/// <summary>
/// Schedules station gifts and selects their contents from paid shlepovend groups.
/// Placement and one-time package lifetimes are delegated to their respective reusable systems.
/// </summary>
/// <remarks>
/// This is an independent periodic scheduler, not a random station GameRule. Its global switch is
/// sponsor_gifts.enabled; disabling it does not delete or disable gifts already present in the world.
/// </remarks>
public sealed partial class SponsorGiftSystem : EntitySystem
{
    /// <summary>Relative per-item weight for each step above the cheapest paid subscription tier.</summary>
    private const float TierWeightMultiplier = 0.25f;

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private StationRandomSpawnSystem _spawn = default!;
    [Dependency] private StationSystem _stations = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars220.SponsorGiftsEnabled, OnEnabledChanged);
        SubscribeLocalEvent<StationEventEligibleComponent, StationPostInitEvent>(OnStationInit);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<SponsorGiftComponent, MapInitEvent>(OnGiftInit,
            before: new[] { typeof(SingleUsePackageSystem) });
    }

    /// <summary>
    /// Re-enabling starts a fresh interval for every station; disabling only gates future spawning.
    /// Missed batches are not accumulated and existing gifts are unaffected.
    /// </summary>
    private void OnEnabledChanged(bool enabled)
    {
        if (!enabled)
            return;

        // Re-enabling starts a full interval instead of releasing overdue batches.
        ResetSchedules();
    }

    /// <summary>
    /// Attaches the default periodic schedule only to stations explicitly eligible for station events.
    /// </summary>
    private void OnStationInit(Entity<StationEventEligibleComponent> ent, ref StationPostInitEvent args)
    {
        var schedule = EnsureComp<StationGiftScheduleComponent>(ent);
        schedule.NextSpawn = _timing.CurTime + schedule.Interval;
    }

    /// <summary>Starts station schedules relative to this round rather than preserving lobby-time deadlines.</summary>
    private void OnRoundStarting(RoundStartingEvent args)
    {
        ResetSchedules();
    }

    /// <summary>Schedules each station's next batch relative to current game time using its own interval.</summary>
    private void ResetSchedules()
    {
        var query = EntityQueryEnumerator<StationGiftScheduleComponent>();
        while (query.MoveNext(out var schedule))
            schedule.NextSpawn = _timing.CurTime + schedule.Interval;
    }

    /// <summary>
    /// Runs due batches only during a round while the CVar is enabled. A failed placement ends that batch;
    /// the next deadline still advances, avoiding a retry storm when a station has no usable floor tiles.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_config.GetCVar(CCVars220.SponsorGiftsEnabled) || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<StationGiftScheduleComponent, StationDataComponent, StationEventEligibleComponent>();
        while (query.MoveNext(out var uid, out var schedule, out var data, out _))
        {
            if (schedule.Interval <= TimeSpan.Zero || _timing.CurTime < schedule.NextSpawn)
                continue;

            schedule.NextSpawn += schedule.Interval;
            // Do not burst-spawn missed batches after a long pause or administrative time change.
            if (schedule.NextSpawn <= _timing.CurTime)
                schedule.NextSpawn = _timing.CurTime + schedule.Interval;

            var spawned = SpawnBatch((uid, schedule, data));
            AnnounceSpawnedGifts((uid, data), spawned);
        }
    }

    /// <summary>
    /// Prepares placement candidates and reward weights once for a due batch. Prepared weights live on
    /// this station only for the synchronous spawn loop, never beyond it or across prototype reloads.
    /// </summary>
    private int SpawnBatch(Entity<StationGiftScheduleComponent, StationDataComponent> station)
    {
        var schedule = station.Comp1;
        if (schedule.Count <= 0 || !_spawn.TryGetSpawnTiles((station.Owner, station.Comp2), out var candidates))
            return 0;

        try
        {
            if (_prototype.TryIndex(schedule.Prototype, out var prototype) &&
                prototype.TryGetComponent<SponsorGiftComponent>(out var gift, Factory))
            {
                if (!TryGetRewardWeights(gift, out var weights))
                {
                    Log.Error($"No eligible rewards for {schedule.Prototype} on {ToPrettyString(station.Owner)}.");
                    return 0;
                }

                schedule.PreparedRewardWeights = weights;
                schedule.PreparedRewardExclusions = new HashSet<EntProtoId>(gift.ExcludedRewards);
            }

            var spawned = 0;
            for (var i = 0; i < schedule.Count; i++)
            {
                if (!_spawn.TrySpawnOnStation((station.Owner, station.Comp2), schedule.Prototype, candidates, out _))
                    break;

                spawned++;
            }

            return spawned;
        }
        finally
        {
            ClearPreparedRewards(schedule);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>() && !args.WasModified<ShlepaRewardGroupPrototype>())
            return;

        var query = AllEntityQuery<StationGiftScheduleComponent>();
        while (query.MoveNext(out var schedule))
            ClearPreparedRewards(schedule);
    }

    private static void ClearPreparedRewards(StationGiftScheduleComponent schedule)
    {
        schedule.PreparedRewardWeights = null;
        schedule.PreparedRewardExclusions = null;
    }

    /// <summary>
    /// Announces a successful scheduled batch only to the target station.
    /// Empty or completely failed batches do not send an announcement.
    /// </summary>
    private void AnnounceSpawnedGifts(Entity<StationDataComponent> station, int spawnedCount)
    {
        if (spawnedCount <= 0)
            return;

        _chat.DispatchStationAnnouncement(station.Owner,
            Loc.GetString("sponsor-gift-announcement"),
            Loc.GetString("sponsor-gift-announcement-sender"));
    }

    /// <summary>
    /// Chooses exactly one reward before SingleUsePackage handles MapInit. Already filled containers are
    /// left intact, and manually spawned gifts still receive rewards when periodic spawning is disabled.
    /// </summary>
    private void OnGiftInit(Entity<SponsorGiftComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<SingleUsePackageComponent>(ent, out var package) || package.Filled)
            return;

        if (!TryGetBatchRewardWeights(ent, out var weights) && !TryGetRewardWeights(ent.Comp, out weights))
        {
            Log.Error("No paid shlepovend items are available for station gifts.");
            return;
        }

        package.Contents.Clear();
        package.Contents.Add(_random.Pick(weights));
    }

    /// <summary>Reuses a batch pool only on its station and only when the gift's exclusions match.</summary>
    private bool TryGetBatchRewardWeights(Entity<SponsorGiftComponent> gift,
        out Dictionary<EntProtoId, float> weights)
    {
        weights = default!;
        var station = _stations.GetOwningStation(gift);
        if (station == null || !TryComp<StationGiftScheduleComponent>(station, out var schedule))
            return false;

        if (schedule.PreparedRewardWeights == null || schedule.PreparedRewardExclusions == null)
            return false;

        if (!gift.Comp.ExcludedRewards.SetEquals(schedule.PreparedRewardExclusions))
            return false;

        weights = schedule.PreparedRewardWeights;
        return true;
    }

    /// <summary>
    /// Builds a deduplicated pool exclusively from paid shlepovend reward groups, not loadouts.
    /// Every higher subscription tier makes an individual item four times rarer; smaller categories
    /// also have fewer lottery tickets in total. Items sold at several paid tiers use the cheapest one.
    /// Staff-only rewards, abstract/non-item prototypes and this gift's exclusions are omitted.
    /// </summary>
    /// <param name="gift">Gift configuration containing reward exclusions.</param>
    /// <param name="weights">Fresh relative per-item weights, not normalized probabilities; empty on failure.</param>
    /// <returns>True if at least one non-abstract item can be selected.</returns>
    private bool TryGetRewardWeights(SponsorGiftComponent gift, out Dictionary<EntProtoId, float> weights)
    {
        var tiers = new Dictionary<EntProtoId, SponsorTier>();
        foreach (var group in _prototype.EnumeratePrototypes<ShlepaRewardGroupPrototype>())
        {
            if (group.RequiredRole is not { } tier || tier < SponsorTier.Shlopa || tier > SponsorTier.CriticalMassShlopa)
                continue;

            foreach (var item in group.Rewards.Keys)
                AddItem(item, tier, tiers);
        }

        weights = new Dictionary<EntProtoId, float>();
        foreach (var (item, tier) in tiers)
        {
            if (gift.ExcludedRewards.Contains(item))
                continue;

            weights.Add(item, MathF.Pow(TierWeightMultiplier, (int)tier - (int)SponsorTier.Shlopa));
        }

        return weights.Count > 0;
    }

    /// <summary>
    /// Adds only concrete item prototypes, deduplicating repeated entries and keeping their cheapest paid tier.
    /// This prevents duplicate vendor entries from increasing a reward's number of lottery tickets.
    /// </summary>
    private void AddItem(EntProtoId item, SponsorTier tier, Dictionary<EntProtoId, SponsorTier> tiers)
    {
        if (!_prototype.TryIndex(item, out var prototype) || prototype.Abstract || !prototype.HasComponent<ItemComponent>())
            return;

        if (!tiers.TryGetValue(item, out var previous) || tier < previous)
            tiers[item] = tier;
    }
}
