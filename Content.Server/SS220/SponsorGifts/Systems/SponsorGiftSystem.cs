// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.SS220.StationRandomSpawn.Systems;
using Content.Server.SS220.SponsorGifts.Components;
using Content.Shared.Item;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Content.Shared.Roles;
using Content.Shared.Prototypes;
using Content.Shared.Random.Helpers;
using Content.Shared.SS220.Discord;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Loadouts;
using Content.Shared.SS220.Shlepovend;
using Content.Shared.SS220.Storage.Components;
using Content.Shared.SS220.Storage.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.SponsorGifts.Systems;

/// <summary>
/// Schedules station gifts and selects their contents from paid loadouts and shlepovend groups.
/// Placement and extract-only storage lifetimes are delegated to their respective reusable systems.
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
    [Dependency] private StationRandomSpawnSystem _spawn = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars220.SponsorGiftsEnabled, OnEnabledChanged);
        SubscribeLocalEvent<StationEventEligibleComponent, StationPostInitEvent>(OnStationInit);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<SponsorGiftComponent, MapInitEvent>(OnGiftInit,
            before: new[] { typeof(SingleUseStorageSystem) });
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

            for (var i = 0; i < schedule.Count; i++)
            {
                if (!_spawn.TrySpawnOnStation((uid, data), schedule.Prototype, out _))
                    break;
            }
        }
    }

    /// <summary>
    /// Chooses exactly one reward before SingleUseStorage handles MapInit. Already filled containers are
    /// left intact, and manually spawned gifts still receive rewards when periodic spawning is disabled.
    /// </summary>
    private void OnGiftInit(Entity<SponsorGiftComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<SingleUseStorageComponent>(ent, out var storage) || storage.Filled)
            return;

        if (!TryGetRewardWeights(ent.Comp, out var weights))
        {
            Log.Error("No paid sponsor loadout items are available for station gifts.");
            return;
        }

        storage.Contents.Clear();
        storage.Contents.Add(_random.Pick(weights));
    }

    /// <summary>
    /// Builds a deduplicated pool from paid SponsorTier loadouts and shlepovend reward groups.
    /// Every higher subscription tier makes an individual item four times rarer; smaller categories
    /// also have fewer lottery tickets in total. Nested loadout effect groups are supported.
    /// Items accessible at several paid tiers belong to the cheapest one. Staff-only rewards and this
    /// gift's configured exclusions are omitted, regardless of which source contributed the item.
    /// </summary>
    /// <param name="gift">Gift configuration containing reward exclusions.</param>
    /// <param name="weights">Fresh relative per-item weights, not normalized probabilities; empty on failure.</param>
    /// <returns>True if at least one non-abstract item can be selected.</returns>
    private bool TryGetRewardWeights(SponsorGiftComponent gift, out Dictionary<EntProtoId, float> weights)
    {
        var tiers = new Dictionary<EntProtoId, SponsorTier>();
        foreach (var loadout in _prototype.EnumeratePrototypes<LoadoutPrototype>())
        {
            SponsorTier? tier = null;
            CollectTier(loadout.Effects, new HashSet<ProtoId<LoadoutEffectGroupPrototype>>(), ref tier);
            if (loadout.SponsorTierLoadoutEffects != null)
                CollectTier(loadout.SponsorTierLoadoutEffects, new HashSet<ProtoId<LoadoutEffectGroupPrototype>>(), ref tier);

            if (tier == null)
                continue;

            AddGear(loadout, tier.Value, tiers);
            if (loadout.StartingGear != null)
                AddGear(_prototype.Index(loadout.StartingGear.Value), tier.Value, tiers);
        }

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
    /// Resolves the cheapest paid requirement through nested effect groups, including sponsor overrides.
    /// The visited set prevents cyclic groups from recursing indefinitely; staff-only requirements do not add a tier.
    /// </summary>
    private void CollectTier(List<LoadoutEffect> effects, HashSet<ProtoId<LoadoutEffectGroupPrototype>> visited,
        ref SponsorTier? tier)
    {
        foreach (var effect in effects)
        {
            if (effect is SharedSponsorTierRequirementLoadoutEffect sponsor &&
                sponsor.Requirement >= SponsorTier.Shlopa && sponsor.Requirement <= SponsorTier.CriticalMassShlopa)
            {
                if (tier == null || sponsor.Requirement < tier.Value)
                    tier = sponsor.Requirement;
            }
            else if (effect is GroupLoadoutEffect group && visited.Add(group.Proto))
            {
                var prototype = _prototype.Index(group.Proto);
                CollectTier(prototype.Effects, visited, ref tier);
                if (prototype.SponsorTierLoadoutEffects != null)
                    CollectTier(prototype.SponsorTierLoadoutEffects, visited, ref tier);
            }
        }
    }

    /// <summary>Collects equipment, hand items and stored items from inline or referenced starting gear.</summary>
    private void AddGear(IEquipmentLoadout gear, SponsorTier tier, Dictionary<EntProtoId, SponsorTier> tiers)
    {
        foreach (var item in gear.Equipment.Values)
            AddItem(item, tier, tiers);
        foreach (var item in gear.Inhand)
            AddItem(item, tier, tiers);
        foreach (var items in gear.Storage.Values)
        {
            foreach (var item in items)
                AddItem(item, tier, tiers);
        }
    }

    /// <summary>
    /// Adds only concrete item prototypes, deduplicating repeated entries and keeping their cheapest paid tier.
    /// This prevents duplicate loadouts from increasing a reward's number of lottery tickets.
    /// </summary>
    private void AddItem(EntProtoId item, SponsorTier tier, Dictionary<EntProtoId, SponsorTier> tiers)
    {
        if (!_prototype.TryIndex(item, out var prototype) || prototype.Abstract || !prototype.HasComponent<ItemComponent>())
            return;

        if (!tiers.TryGetValue(item, out var previous) || tier < previous)
            tiers[item] = tier;
    }
}
