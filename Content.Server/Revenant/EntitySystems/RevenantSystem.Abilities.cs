using Content.Shared.Popups;
using Content.Shared.Damage;
using Content.Shared.Revenant;
using Robust.Shared.Random;
using Content.Shared.Tag;
using Content.Shared.Storage.Components;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.Ghost;
using Robust.Shared.Physics;
using Content.Shared.Throwing;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Bed.Sleep;
using System.Linq;
using System.Numerics;
using Content.Server.Revenant.Components;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Revenant.Components;
using Content.Shared.SSDIndicator;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;
using Robust.Shared.Map.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Content.Server.NPC.HTN;
using Robust.Server.GameObjects;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private readonly EmagSystem _emagSystem = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly EntityStorageSystem _entityStorage = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly MobThresholdSystem _mobThresholdSystem = default!;
    [Dependency] private readonly GhostSystem _ghost = default!;
    [Dependency] private readonly TileSystem _tile = default!;
    [Dependency] private readonly EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private readonly SharedTransformSystem _transformSystem = default!;
    [Dependency] private readonly PoweredLightSystem _poweredLight = default!; //ss220 revenant buff
    [Dependency] private readonly SharedMapSystem _mapSystem = default!;

    //SS220-revenant-update begin
    [Dependency] private SharedMindSystem _harvestMind = default!;
    [Dependency] private ISharedPlayerManager _harvestPlayers = default!;
    [Dependency] private SharedContainerSystem _revenantContainers = default!;
    //SS220-revenant-update end

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private void InitializeAbilities()
    {
        SubscribeLocalEvent<RevenantComponent, UserActivateInWorldEvent>(OnInteract);
        SubscribeLocalEvent<RevenantComponent, SoulEvent>(OnSoulSearch);
        SubscribeLocalEvent<RevenantComponent, HarvestEvent>(OnHarvest);

        SubscribeLocalEvent<RevenantComponent, RevenantDefileActionEvent>(OnDefileAction);
        SubscribeLocalEvent<RevenantComponent, RevenantOverloadLightsActionEvent>(OnOverloadLightsAction);
        SubscribeLocalEvent<RevenantComponent, RevenantBlightActionEvent>(OnBlightAction);
        SubscribeLocalEvent<RevenantComponent, RevenantMalfunctionActionEvent>(OnMalfunctionAction);
    }

    private void OnInteract(EntityUid uid, RevenantComponent component, UserActivateInWorldEvent args)
    {
        if (args.Handled || !CanUseAbility(uid, component, 0)) //SS220-revenant-update
            return;

        if (args.Target == args.User)
            return;
        var target = args.Target;

        if (HasComp<PoweredLightComponent>(target))
        {
            args.Handled = _ghost.DoGhostBooEvent(target);
            return;
        }

        if (!HasComp<MobStateComponent>(target) || !HasComp<HumanoidProfileComponent>(target) || HasComp<RevenantComponent>(target)
            || HasComp<HTNComponent>(target)) // ss220 rev cant harvest NPC
            return;

        args.Handled = true;
        if (!TryComp<EssenceComponent>(target, out var essence) || !essence.SearchComplete)
        {
            EnsureComp<EssenceComponent>(target);
            BeginSoulSearchDoAfter(uid, target, component);
        }
        else
        {
            BeginHarvestDoAfter(uid, target, component, essence);
        }

        args.Handled = true;
    }

    private void BeginSoulSearchDoAfter(EntityUid uid, EntityUid target, RevenantComponent revenant)
    {
        var searchDoAfter = new DoAfterArgs(EntityManager, uid, revenant.SoulSearchDuration, new SoulEvent(), uid, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2
        };

        if (!_doAfter.TryStartDoAfter(searchDoAfter))
            return;

        _popup.PopupEntity(Loc.GetString("revenant-soul-searching", ("target", target)), uid, uid, PopupType.Medium);
    }

    private void OnSoulSearch(EntityUid uid, RevenantComponent component, SoulEvent args)
    {
        if (args.Handled || args.Cancelled || !CanUseAbility(uid, component, 0)) //SS220-revenant-update
            return;

        if (!TryComp<EssenceComponent>(args.Args.Target, out var essence))
            return;
        essence.SearchComplete = true;

        string message;
        switch (essence.EssenceAmount)
        {
            case <= 45:
                message = "revenant-soul-yield-low";
                break;
            case >= 90:
                message = "revenant-soul-yield-high";
                break;
            default:
                message = "revenant-soul-yield-average";
                break;
        }
        _popup.PopupEntity(Loc.GetString(message, ("target", args.Args.Target)), args.Args.Target.Value, uid, PopupType.Medium);

        args.Handled = true;
    }

    //SS220-revenant-update begin
    private bool CanHarvest(EntityUid uid, EntityUid target, RevenantComponent revenant, EssenceComponent essence,
        EntityUid? connectedLivingMind = null)
    //SS220-revenant-update end
    {
        //SS220-revenant-update begin
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return false;
        //SS220-revenant-update end

        if (essence.Harvested)
        {
            _popup.PopupEntity(Loc.GetString("revenant-soul-harvested"), target, uid, PopupType.SmallCaution);
            return false; //SS220-revenant-update
        }

        //SS220-revenant-update begin
        if (!HasComp<HumanoidProfileComponent>(target) ||
            HasComp<RevenantComponent>(target) || HasComp<HTNComponent>(target) ||
            !TryComp<MobStateComponent>(target, out var mobState))
        //SS220-revenant-update end
        {
            _popup.PopupEntity(Loc.GetString("revenant-soul-too-powerful"), target, uid);
            return false; //SS220-revenant-update
        }

        //SS220-revenant-update begin
        // SSD automatically causes SleepingComponent. Reject new harvests of disconnected players;
        // a legitimately started harvest does not become invalid just because the same victim disconnects.
        if (mobState.CurrentState != MobState.Dead && IsPlayerUnavailable(target, connectedLivingMind))
        //SS220-revenant-update end
        {
            //SS220-revenant-update begin
            _popup.PopupEntity(Loc.GetString("ss220-revenant-soul-ssd"), target, uid, PopupType.SmallCaution);
            return false;
            //SS220-revenant-update end
        }

        //SS220-revenant-update begin
        if (mobState.CurrentState == MobState.Alive && !HasComp<SleepingComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("revenant-soul-too-powerful"), target, uid);
            return false;
        }

        if (_revenantContainers.IsEntityInContainer(target) || !_interact.InRangeUnobstructed(uid, target, 2))
        {
            _popup.PopupEntity(Loc.GetString("revenant-soul-too-powerful"), target, uid);
            return false;
        }

        return CanUseAbility(uid, revenant, 0);
        //SS220-revenant-update end
    }

    //SS220-revenant-update begin
    /// <summary>
    /// Checks the current player session and body attachment instead of treating all sleeping mobs as SSD.
    /// A mindless body is not an SSD player.
    /// </summary>
    private bool IsPlayerUnavailable(EntityUid target, EntityUid? connectedLivingMind)
    {
        if (!_harvestMind.TryGetMind(target, out var mindId, out var mind) || mind.UserId is not { } userId)
            return false;

        // Only this living player, validated when this exact do-after began, may disconnect mid-harvest.
        if (!_harvestPlayers.TryGetSessionById(userId, out var session) || session.Status != SessionStatus.InGame)
            return mindId != connectedLivingMind;

        return session.AttachedEntity != target ||
               (TryComp<SSDIndicatorComponent>(target, out var ssd) && ssd.IsSSD);
    }

    private void BeginHarvestDoAfter(EntityUid uid, EntityUid target, RevenantComponent revenant, EssenceComponent essence)
    {
        if (!CanHarvest(uid, target, revenant, essence))
            return;

        EntityUid? connectedLivingMind = null;
        if ((_mobState.IsAlive(target) || _mobState.IsCritical(target)) &&
            _harvestMind.TryGetMind(target, out var mindId, out var mind) && mind.UserId != null)
            connectedLivingMind = mindId;

        var harvest = new HarvestEvent { ConnectedLivingMind = connectedLivingMind };
        var doAfter = new DoAfterArgs(EntityManager, uid, revenant.HarvestDebuffs.X, harvest, uid, target: target)
    //SS220-revenant-update end
        {
            DistanceThreshold = 2,
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = false, // stuns itself
        };

        if (!_doAfter.TryStartDoAfter(doAfter, out var id)) //SS220-revenant-update
            return;

        //SS220-revenant-update begin
        if (!TryUseAbility(uid, revenant, 0, revenant.HarvestDebuffs))
        {
            _doAfter.Cancel(id);
            return;
        }
        //SS220-revenant-update end

        _appearance.SetData(uid, RevenantVisuals.Harvesting, true);
        _popup.PopupEntity(Loc.GetString("revenant-soul-begin-harvest", ("target", target)), target, PopupType.Large); //SS220-revenant-update
    }

    private void OnHarvest(EntityUid uid, RevenantComponent component, HarvestEvent args)
    {
        //SS220-revenant-update begin
        _appearance.SetData(uid, RevenantVisuals.Harvesting, false);
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target ||
            !TryComp<EssenceComponent>(target, out var essence) ||
            !CanHarvest(uid, target, component, essence, args.ConnectedLivingMind))
            return;

        var resultMessage = Loc.GetString("revenant-soul-finish-harvest", ("target", target));
        var amount = essence.EssenceAmount;
        var wasLiving = _mobState.IsAlive(target) || _mobState.IsCritical(target);
        // Reserve the soul before raising damage/state events. Another completing harvest cannot claim it.
        essence.Harvested = true;
        if (wasLiving)
        //SS220-revenant-update end
        {
            //SS220-revenant-update begin
            if (!_mobThresholdSystem.TryGetThresholdForState(target, MobState.Dead, out var deathDamage))
            {
                essence.Harvested = false;
                return;
            }
            var dspec = new DamageSpecifier { DamageDict = { ["Cold"] = deathDamage.Value } };
            _damage.ChangeDamage(target, dspec, true, origin: uid);
            if (!TerminatingOrDeleted(target) && !_mobState.IsDead(target))
            {
                essence.Harvested = false;
                return;
            }
            component.EssenceRegenCap += component.MaxEssenceUpgradeAmount;
            _popup.PopupEntity(Loc.GetString("revenant-max-essence-increased"), uid, uid);
            //SS220-revenant-update end
        }

        //SS220-revenant-update begin
        args.Handled = true;
        if (!ChangeEssenceAmount(uid, amount, component))
        //SS220-revenant-update end
            return;

        _store.TryAddCurrency(new Dictionary<string, FixedPoint2>
            { { component.StolenEssenceCurrencyPrototype, amount } }, uid); //SS220-revenant-update
        _popup.PopupEntity(resultMessage, uid, PopupType.LargeCaution); //SS220-revenant-update
    }

    private void OnDefileAction(EntityUid uid, RevenantComponent component, RevenantDefileActionEvent args)
    {
        if (args.Handled)
            return;

        //SS220-revenant-update begin
        var xform = Transform(uid);
        if (!TryComp<MapGridComponent>(xform.GridUid, out var map) ||
            !TryUseAbility(uid, component, component.DefileCost, component.DefileDebuffs))
        //SS220-revenant-update end
            return;

        args.Handled = true;
        _counterplay.TryDispelWards(uid, component.DefileRadius); //SS220-revenant-update
        var tiles = _mapSystem.GetTilesIntersecting(
            xform.GridUid.Value,
            map,
            Box2.CenteredAround(_transformSystem.GetWorldPosition(xform),
            new Vector2(component.DefileRadius * 2))) //SS220-revenant-update
            .ToArray();

        _random.Shuffle(tiles);

        for (var i = 0; i < component.DefileTilePryAmount; i++)
        {
            if (!tiles.TryGetValue(i, out var value))
                continue;
            _tile.PryTile(value);
        }

        var lookup = _lookup.GetEntitiesInRange(uid, component.DefileRadius, LookupFlags.Approximate | LookupFlags.Static);
        var entities = _lookup.GetEntitiesInRange(uid, component.DefileRadius); //ss220 revenant buff //new one for lights breaking
        var tags = GetEntityQuery<TagComponent>();
        var entityStorage = GetEntityQuery<EntityStorageComponent>();
        var items = GetEntityQuery<ItemComponent>();
        var lights = GetEntityQuery<PoweredLightComponent>();

        foreach (var ent in lookup)
        {
            //break windows
            if (tags.HasComponent(ent) && _tag.HasTag(ent, WindowTag))
            {
                //hardcoded damage specifiers til i die.
                var dspec = new DamageSpecifier();
                dspec.DamageDict.Add("Structural", 55); //ss220 Revenant buff //that isn't buff, but.. Uhh, balance?
                _damage.TryChangeDamage(ent, dspec, origin: uid);
            }

            if (!_random.Prob(component.DefileEffectChance))
                continue;

            //randomly opens some lockers and such.
            if (entityStorage.TryGetComponent(ent, out var entstorecomp))
                _entityStorage.OpenStorage(ent, entstorecomp);

            //chucks shit
            if (items.HasComponent(ent) &&
                TryComp<PhysicsComponent>(ent, out var phys) && phys.BodyType != BodyType.Static)
                _throwing.TryThrow(ent, _random.NextAngle().ToWorldVec());

        //ss220 Revenant buff start
            //flicker lights
            //if (lights.HasComponent(ent))
            //    _ghost.DoGhostBooEvent(ent);
        }
        //break lights in defile radius
        foreach (var entity in entities)
        {
            if (!_random.Prob(component.DefileEffectChance + 0.3f)) //slightly bigger chance to destroy a light, 80%
                continue;

            if (!lights.TryGetComponent(entity, out var lightComp))
                continue;

            _poweredLight.TryDestroyBulb(entity, lightComp);
        }
        //ss220 Revenant buff end
    }

    private void OnOverloadLightsAction(EntityUid uid, RevenantComponent component, RevenantOverloadLightsActionEvent args)
    {
        if (args.Handled || !CanUseAbility(uid, component, component.OverloadCost)) //SS220-revenant-update
            return;

        //SS220-revenant-update begin
        var targets = _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, component.OverloadRadius);
        var selected = new Dictionary<EntityUid, EntityUid>();
        foreach (var target in targets)
        {
            if (target.Owner == uid || !_mobState.IsAlive(target.Owner) || _revenantContainers.IsEntityInContainer(target.Owner) ||
                !_interact.InRangeUnobstructed(uid, target.Owner, component.OverloadRadius))
                continue;

            var targetCoords = Transform(target.Owner).Coordinates;
            EntityUid? closest = null;
            var best = float.MaxValue;
            foreach (var light in _lookup.GetEntitiesInRange<PoweredLightComponent>(targetCoords, component.OverloadZapRadius))
            {
                if (selected.ContainsKey(light.Owner) || HasComp<RevenantOverloadedLightsComponent>(light.Owner) ||
                    !TryComp<PointLightComponent>(light.Owner, out var point) || !point.Enabled ||
                    !targetCoords.TryDistance(EntityManager, Transform(light.Owner).Coordinates, out var distance) || distance >= best ||
                    !_interact.InRangeUnobstructed(light.Owner, target.Owner, component.OverloadZapRadius) ||
                    !_interact.InRangeUnobstructed(uid, light.Owner, component.OverloadRadius))
                    continue;

                closest = light.Owner;
                best = distance;
            }

            if (closest is { } source)
                selected.Add(source, target.Owner);
        }

        if (selected.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-no-overload-targets"), uid, uid);
            return;
        }

        if (!TryApplyValidatedAbility(uid, component, component.OverloadCost, component.OverloadDebuffs))
        //SS220-revenant-update end
            return;

        args.Handled = true;
        //SS220-revenant-update begin
        foreach (var (light, target) in selected)
            EnsureComp<RevenantOverloadedLightsComponent>(light).Target = target;
        //SS220-revenant-update end
    }

    private void OnBlightAction(EntityUid uid, RevenantComponent component, RevenantBlightActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryUseAbility(uid, component, component.BlightCost, component.BlightDebuffs))
            return;

        args.Handled = true;
        // TODO: When disease refactor is in.
    }

    private void OnMalfunctionAction(EntityUid uid, RevenantComponent component, RevenantMalfunctionActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryUseAbility(uid, component, component.MalfunctionCost, component.MalfunctionDebuffs))
            return;

        args.Handled = true;

        foreach (var ent in _lookup.GetEntitiesInRange(uid, component.MalfunctionRadius))
        {
            if (_whitelistSystem.IsWhitelistFail(component.MalfunctionWhitelist, ent) ||
                _whitelistSystem.IsWhitelistPass(component.MalfunctionBlacklist, ent))
                continue;

            _emagSystem.TryEmagEffect(uid, uid, ent);
        }
    }
}
