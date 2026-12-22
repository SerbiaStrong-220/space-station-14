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

public sealed partial class SponsorGiftSystem : EntitySystem
{
    private const float TierWeightMultiplier = 0.25f;

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private StationRandomSpawnSystem _spawn = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars220.SponsorGiftsEnabled, OnEnabledChanged);
        SubscribeLocalEvent<StationPostInitEvent>(OnStationInit);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<SponsorGiftComponent, MapInitEvent>(OnGiftInit,
            before: new[] { typeof(SingleUseStorageSystem) });
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (!enabled)
            return;

        // Re-enabling starts a full interval instead of releasing overdue batches.
        ResetSchedules();
    }

    private void OnStationInit(ref StationPostInitEvent args)
    {
        if (HasComp<StationEventEligibleComponent>(args.Station))
        {
            var schedule = EnsureComp<StationGiftScheduleComponent>(args.Station);
            schedule.NextSpawn = _timing.CurTime + schedule.Interval;
        }
    }

    private void OnRoundStarting(RoundStartingEvent args)
    {
        ResetSchedules();
    }

    private void ResetSchedules()
    {
        var query = EntityQueryEnumerator<StationGiftScheduleComponent>();
        while (query.MoveNext(out var schedule))
            schedule.NextSpawn = _timing.CurTime + schedule.Interval;
    }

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

    private void OnGiftInit(Entity<SponsorGiftComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<SingleUseStorageComponent>(ent, out var storage) || storage.Filled)
            return;

        if (!TryGetRewardWeights(out var weights))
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
    /// Items accessible at several paid tiers belong to the cheapest one. Staff-only rewards are excluded.
    /// </summary>
    public bool TryGetRewardWeights(out Dictionary<EntProtoId, float> weights)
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
            weights.Add(item, MathF.Pow(TierWeightMultiplier, (int)tier - (int)SponsorTier.Shlopa));

        return weights.Count > 0;
    }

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

    private void AddItem(EntProtoId item, SponsorTier tier, Dictionary<EntProtoId, SponsorTier> tiers)
    {
        if (!_prototype.TryIndex(item, out var prototype) || prototype.Abstract || !prototype.HasComponent<ItemComponent>())
            return;

        if (!tiers.TryGetValue(item, out var previous) || tier < previous)
            tiers[item] = tier;
    }
}
