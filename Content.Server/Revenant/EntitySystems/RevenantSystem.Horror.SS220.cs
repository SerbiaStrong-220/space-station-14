// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.SS220.Hallucination;
using Content.Server.SS220.Revenant;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Revenant;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private IGameTiming _horrorTiming = default!;
    [Dependency] private RevenantPossessedItemSystem _possession = default!;
    [Dependency] private HallucinationSystem _horrorHallucinations = default!;
    [Dependency] private SharedAudioSystem _nightmareAudio = default!;
    [Dependency] private MovementModStatusSystem _horrorMovement = default!;
    [Dependency] private SharedStaminaSystem _horrorStamina = default!;

    private static readonly EntProtoId BlightSlowdown = "RevenantBlightSlowdown";
    private const int MaxManifestPopups = 12;

    private void InitializeHorrorAbilities()
    {
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantManifestActionEvent>(OnManifest);
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantPoltergeistActionEvent>(OnPoltergeist);
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantVortexActionEvent>(OnVortex);
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantScatterActionEvent>(OnScatter);
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantNightmareActionEvent>(OnNightmare);
    }

    /// <summary>
    /// Returns passive regeneration plus the short, non-stacking reward for new witnesses.
    /// </summary>
    private FixedPoint2 GetEssenceRegen(EntityUid uid, RevenantComponent revenant)
    {
        var regen = revenant.EssencePerSecond;
        if (TryComp<RevenantHorrorComponent>(uid, out var horror) && horror.WitnessRegenUntil > _horrorTiming.CurTime)
            regen += horror.ActiveWitnessRegen;

        return regen;
    }

    private void OnManifest(EntityUid uid, RevenantHorrorComponent horror, RevenantManifestActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant))
            return;

        var debuffs = new Vector2((float) horror.ManifestStun.TotalSeconds, (float) horror.ManifestReveal.TotalSeconds);
        if (!TryUseAbility(uid, revenant, 0, debuffs, activateAura: false))
            return;

        args.Handled = true;
        var witnesses = _lookup.GetEntitiesInRange<MindContainerComponent>(Transform(uid).Coordinates, horror.WitnessRadius);
        var newMinds = new List<EntityUid>();
        var popups = 0;
        foreach (var witness in witnesses)
        {
            if (popups >= MaxManifestPopups && newMinds.Count >= horror.MaxNewWitnesses)
                break;

            var target = witness.Owner;
            if (target == uid || witness.Comp.Mind is not { } mind || !TryComp<ActorComponent>(target, out var actor) ||
                actor.PlayerSession.Status != Robust.Shared.Enums.SessionStatus.InGame ||
                actor.PlayerSession.AttachedEntity != target ||
                !HasComp<HumanoidProfileComponent>(target) || !_mobState.IsAlive(target) ||
                _containerSystem.IsEntityInContainer(target) ||
                !_interact.InRangeUnobstructed(uid, target, horror.WitnessRadius))
                continue;

            if (popups < MaxManifestPopups)
            {
                _popup.PopupEntity(Loc.GetString("revenant-manifest-witness"), target, target, PopupType.LargeCaution);
                popups++;
            }

            if (newMinds.Count < horror.MaxNewWitnesses && !horror.RewardedWitnessMinds.Contains(mind) && !newMinds.Contains(mind))
                newMinds.Add(mind);
        }

        if (newMinds.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-manifest-no-new-witnesses"), uid, uid);
            return;
        }

        var reward = horror.WitnessReward * newMinds.Count;
        if (!_store.TryAddCurrency(new Dictionary<string, FixedPoint2>
            { { revenant.StolenEssenceCurrencyPrototype, reward } }, uid))
            return;

        horror.RewardedWitnessMinds.UnionWith(newMinds);
        horror.ActiveWitnessRegen = horror.WitnessRegenBonus * newMinds.Count;
        horror.WitnessRegenUntil = _horrorTiming.CurTime + horror.WitnessRegenDuration;
        _popup.PopupEntity(Loc.GetString("revenant-manifest-reward", ("count", newMinds.Count), ("amount", reward)), uid, uid);
    }

    private void OnPoltergeist(EntityUid uid, RevenantHorrorComponent horror, RevenantPoltergeistActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant))
            return;

        if (!CanUseAbility(uid, revenant, horror.PoltergeistCost))
            return;

        var center = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        var items = GetNearbyLooseItems(uid, center, horror.PoltergeistRadius, horror.PoltergeistMaxItems);
        if (items.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-loose-items"), uid, uid);
            return;
        }

        if (!TryApplyValidatedAbility(uid, revenant, horror.PoltergeistCost, horror.PoltergeistDebuffs))
            return;

        args.Handled = true;
        foreach (var (item, _) in items)
            _possession.TryPossess(item, uid, horror.PoltergeistDuration, horror.PoltergeistThrows);
    }

    private void OnVortex(EntityUid uid, RevenantHorrorComponent horror, RevenantVortexActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant) ||
            !args.Target.IsValid(EntityManager) || _containerSystem.IsEntityInContainer(uid))
            return;

        if (!CanUseAbility(uid, revenant, horror.VortexCost))
            return;

        var source = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        var center = _transformSystem.ToMapCoordinates(args.Target);
        if (source.MapId == MapId.Nullspace || source.MapId != center.MapId ||
            !float.IsFinite(center.Position.X) || !float.IsFinite(center.Position.Y) ||
            !_interact.InRangeUnobstructed(source, center, horror.VortexRange, predicate: entity => entity == uid))
            return;

        args.Handled = TryMoveItems(uid, revenant, horror, center, scatter: false);
    }

    private void OnScatter(EntityUid uid, RevenantHorrorComponent horror, RevenantScatterActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant) ||
            !CanUseAbility(uid, revenant, horror.ScatterCost))
            return;

        var center = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        args.Handled = TryMoveItems(uid, revenant, horror, center, scatter: true);
    }

    private bool TryMoveItems(EntityUid uid, RevenantComponent revenant, RevenantHorrorComponent horror,
        MapCoordinates center, bool scatter)
    {
        var items = GetNearbyLooseItems(uid, center, horror.VortexRadius, horror.VortexMaxItems, excludeCenter: true);
        if (items.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-loose-items"), uid, uid);
            return false;
        }

        var cost = scatter ? horror.ScatterCost : horror.VortexCost;
        var debuffs = scatter ? horror.ScatterDebuffs : horror.VortexDebuffs;
        if (!TryApplyValidatedAbility(uid, revenant, cost, debuffs))
            return false;

        foreach (var (item, _) in items)
        {
            var offset = _transformSystem.GetWorldPosition(item) - center.Position;
            var direction = scatter ? Vector2.Normalize(offset) * horror.VortexRadius : -offset;
            _possession.TryThrowLooseItem(item, direction, uid);
        }

        return true;
    }

    private List<(EntityUid Item, float Distance)> GetNearbyLooseItems(EntityUid uid, MapCoordinates center,
        float radius, int maxItems, bool excludeCenter = false)
    {
        if (maxItems <= 0 || radius <= 0 || center.MapId == MapId.Nullspace)
            return [];

        var source = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        var radiusSquared = radius * radius;
        var selected = new List<(EntityUid Item, float Distance)>(Math.Min(maxItems, 16));
        foreach (var item in _lookup.GetEntitiesInRange<ItemComponent>(center, radius,
                     LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            var itemPos = _transformSystem.ToMapCoordinates(Transform(item).Coordinates);
            var distance = Vector2.DistanceSquared(center.Position, itemPos.Position);
            if (itemPos.MapId != center.MapId || !float.IsFinite(distance) || (excludeCenter && distance < 0.01f) ||
                Vector2.DistanceSquared(source.Position, itemPos.Position) > radiusSquared)
                continue;

            // Keep only the nearest usable objects. A farther object cannot displace an already
            // validated nearer object, so it needs neither the component blacklist nor raycasts.
            var index = selected.Count;
            while (index > 0)
            {
                var previous = selected[index - 1];
                if (previous.Distance < distance ||
                    (previous.Distance == distance && previous.Item.CompareTo(item.Owner) <= 0))
                    break;

                index--;
            }

            if (index >= maxItems || !_possession.CanPossess(item))
                continue;

            if (!_interact.InRangeUnobstructed(uid, item.Owner, radius))
                continue;

            if (center != source && !_interact.InRangeUnobstructed(center, itemPos, radius,
                    predicate: entity => entity == uid || entity == item.Owner))
                continue;

            if (selected.Count == maxItems)
                selected.RemoveAt(selected.Count - 1);

            selected.Insert(index, (item.Owner, distance));
        }

        return selected;
    }

    /// <summary>
    /// Applies a short, non-contagious weakening rather than an additional lethal attack.
    /// </summary>
    private bool TryUseBlight(EntityUid uid, RevenantComponent revenant)
    {
        if (!TryComp<RevenantHorrorComponent>(uid, out var horror) || !CanUseAbility(uid, revenant, revenant.BlightCost))
            return false;

        var victims = new List<EntityUid>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, revenant.BlightRadius))
        {
            if (mob.Owner == uid || !_mobState.IsAlive(mob.Owner) || !HasComp<HumanoidProfileComponent>(mob.Owner) ||
                HasComp<MindShieldComponent>(mob.Owner) || _containerSystem.IsEntityInContainer(mob.Owner) ||
                !_interact.InRangeUnobstructed(uid, mob.Owner, revenant.BlightRadius))
                continue;

            victims.Add(mob.Owner);
        }

        if (victims.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-vulnerable-targets"), uid, uid);
            return false;
        }

        if (!TryApplyValidatedAbility(uid, revenant, revenant.BlightCost, revenant.BlightDebuffs))
            return false;

        foreach (var victim in victims)
        {
            _horrorMovement.TryUpdateMovementSpeedModDuration(victim, BlightSlowdown, horror.BlightDuration, horror.BlightSpeed);
            _horrorStamina.TakeStaminaDamage(victim, horror.BlightStamina, source: uid);
            _popup.PopupEntity(Loc.GetString("revenant-blight-victim"), victim, victim, PopupType.MediumCaution);
        }
        return true;
    }

    /// <summary>
    /// Projects a localized nightmare onto the crew without manifesting the revenant.
    /// The area and targets must be reachable; repeated casts cannot stack or extend the same nightmare.
    /// </summary>
    private void OnNightmare(EntityUid uid, RevenantHorrorComponent horror, RevenantNightmareActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant) ||
            !args.Target.IsValid(EntityManager) || _containerSystem.IsEntityInContainer(uid))
            return;

        var origin = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        var center = _transformSystem.ToMapCoordinates(args.Target);
        if (origin.MapId == MapId.Nullspace || origin.MapId != center.MapId ||
            !float.IsFinite(center.Position.X) || !float.IsFinite(center.Position.Y))
            return;

        if (!CanUseAbility(uid, revenant, horror.NightmareCost))
            return;

        if (!_interact.InRangeUnobstructed(origin, center, horror.NightmareRange, predicate: entity => entity == uid))
            return;

        if (horror.NightmareMaxTargets <= 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-vulnerable-targets"), uid, uid);
            return;
        }

        var victims = new List<(EntityUid Target, float Distance)>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, horror.NightmareRadius))
        {
            var target = mob.Owner;
            if (target == uid || !_mobState.IsAlive(target) || !HasComp<ActorComponent>(target) ||
                !HasComp<HumanoidProfileComponent>(target) || _containerSystem.IsEntityInContainer(target) ||
                _horrorHallucinations.TryFindHallucination(target, horror.Nightmare) ||
                !_horrorHallucinations.CanAdd(target, horror.Nightmare))
                continue;

            var position = _transformSystem.ToMapCoordinates(Transform(target).Coordinates);
            if (!_interact.InRangeUnobstructed(center, position, horror.NightmareRadius,
                    predicate: entity => entity == uid || entity == target))
                continue;

            victims.Add((target, Vector2.DistanceSquared(center.Position, position.Position)));
        }

        if (victims.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-vulnerable-targets"), uid, uid);
            return;
        }

        // All validation is complete before essence is spent. No corporeal or stun duration is applied.
        if (!TryApplyValidatedAbility(uid, revenant, horror.NightmareCost, Vector2.Zero))
            return;

        args.Handled = true;
        victims.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var affected = 0;
        foreach (var victim in victims)
        {
            if (affected >= horror.NightmareMaxTargets)
                break;

            if (!_horrorHallucinations.TryAdd(victim.Target, horror.Nightmare))
                continue;

            affected++;
            _nightmareAudio.PlayGlobal(horror.NightmareSound, victim.Target);
            _popup.PopupEntity(Loc.GetString("revenant-nightmare-victim"), victim.Target, victim.Target, PopupType.MediumCaution);
        }

        _popup.PopupEntity(Loc.GetString("revenant-nightmare-result", ("count", affected)), uid, uid);
    }
}
