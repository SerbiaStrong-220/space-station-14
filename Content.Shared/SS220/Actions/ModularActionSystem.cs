// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using Content.Shared.Actions;
using Content.Shared.EntityEffects;
using Content.Shared.Magic;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Actions;

/// <summary>Executes modular actions on the server and reports whether any effect may have been applied.</summary>
public sealed partial class ModularActionSystem : EntitySystem
{
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedMagicSystem _magic = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<InstantModularActionEvent>(OnInstant);
        SubscribeLocalEvent<EntityModularActionEvent>(OnEntity);
        SubscribeLocalEvent<WorldModularActionEvent>(OnWorld);
    }

    private void OnInstant(InstantModularActionEvent args)
    {
        if (TryComp(args.Performer, out TransformComponent? caster))
            Execute(args, null, caster.Coordinates);
    }

    private void OnEntity(EntityModularActionEvent args)
    {
        if (TryComp(args.Target, out TransformComponent? target))
            Execute(args, args.Target, target.Coordinates);
    }

    private void OnWorld(WorldModularActionEvent args)
    {
        Execute(args, args.Entity, args.Target);
    }

    private void Execute(BaseActionEvent args, EntityUid? target, EntityCoordinates position)
    {
        if (!_net.IsServer || args.Handled ||
            !TryComp<ModularActionComponent>(args.Action, out var modular) ||
            TerminatingOrDeleted(args.Performer) || !position.IsValid(EntityManager) ||
            (target is { } entity && TerminatingOrDeleted(entity)) ||
            _transform.GetMapId(position) != Transform(args.Performer).MapID)
        {
            return;
        }

        args.Handled |= ApplyEffects(args.Performer, args.Performer, modular.CasterEffects);
        if (target is { } targetUid)
            args.Handled |= ApplyEffects(args.Performer, targetUid, modular.TargetEffects);

        foreach (var effect in modular.PositionEffects)
        {
            if (TerminatingOrDeleted(args.Performer) || !position.IsValid(EntityManager))
                break;

            args.Handled |= ApplyPositionEffect(args.Performer, position, effect);
        }
    }

    private bool ApplyEffects(EntityUid caster, EntityUid recipient, List<EntityEffect> effects)
    {
        var handled = false;
        foreach (var effect in effects)
        {
            if (TerminatingOrDeleted(caster) || TerminatingOrDeleted(recipient))
                break;

            // Legacy handlers may have changed state. Consume the cost unless we know that nothing was applied.
            handled |= _effects.ApplyCheckedEffect(recipient, effect, user: caster) != EntityEffectResult.NotApplied;
        }

        return handled;
    }

    private bool ApplyPositionEffect(EntityUid caster, EntityCoordinates position, ModularPositionEffect effect)
    {
        var handled = false;
        foreach (var prototype in effect.Spawn)
        {
            if (TerminatingOrDeleted(caster) || !position.IsValid(EntityManager))
            {
                return handled;
            }

            SpawnAtPosition(prototype, position);
            handled = true;
        }

        if (TerminatingOrDeleted(caster) || !position.IsValid(EntityManager))
        {
            return handled;
        }

        if (effect.Projectile is { } projectile)
        {
            handled |= _magic.TryLaunchSpellProjectile(caster, position, projectile);
        }

        if (effect.AreaEffects.Count == 0 || !float.IsFinite(effect.Radius) || effect.Radius <= 0)
            return handled;

        foreach (var entity in _lookup.GetEntitiesInRange(position, effect.Radius, LookupFlags.Dynamic | LookupFlags.Static))
        {
            if ((!effect.IncludeCaster && entity == caster) || _whitelist.IsWhitelistFail(effect.AreaWhitelist, entity))
                continue;

            handled |= ApplyEffects(caster, entity, effect.AreaEffects);
        }

        return handled;
    }
}
