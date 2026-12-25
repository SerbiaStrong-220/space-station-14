// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.SS220.Weapons.FreezeGun;
using Content.Shared.SS220.Weapons.GunKnowledgeRequirement;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedGunKnowledgeRequirementSystem _knowledge = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly EntProtoId IceVisualPrototype = "SS220FreezeGunIceVisual";

    public override void Initialize()
    {
        base.Initialize();
        InitializeUi();

        SubscribeLocalEvent<FreezeGunComponent, AmmoShotEvent>(OnShot);
        SubscribeLocalEvent<FreezeGunProjectileComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<FreezeGunFrozenComponent, ComponentRemove>(OnFrozenRemove);
    }

    private void OnShot(Entity<FreezeGunComponent> gun, ref AmmoShotEvent args)
    {
        var duration = TimeSpan.FromSeconds(Math.Clamp(gun.Comp.FreezeDurationSeconds,
            FreezeGunComponent.MinDurationSeconds, FreezeGunComponent.MaxDurationSeconds));

        foreach (var projectile in args.FiredProjectiles)
        {
            if (TryComp<FreezeGunProjectileComponent>(projectile, out var freeze))
                freeze.FreezeDuration = duration;
        }
    }

    private void OnProjectileHit(Entity<FreezeGunProjectileComponent> projectile, ref ProjectileHitEvent args)
    {
        var duration = projectile.Comp.FreezeDuration;
        if (duration <= TimeSpan.Zero || TerminatingOrDeleted(args.Target) || !HasComp<MobStateComponent>(args.Target))
            return;

        var frozen = EnsureComp<FreezeGunFrozenComponent>(args.Target);
        frozen.EndTime = _timing.CurTime + duration;

        if (args.Shooter is { } shooter && !TerminatingOrDeleted(shooter))
        {
            _adminLog.Add(LogType.Stamina, LogImpact.Medium,
                $"{shooter:user} froze {args.Target:target} with {projectile.Owner:projectile} for {duration.TotalSeconds} seconds");
        }
        else
        {
            _adminLog.Add(LogType.Stamina, LogImpact.Medium,
                $"{args.Target:target} was frozen by {projectile.Owner:projectile} for {duration.TotalSeconds} seconds");
        }

        if (frozen.IceVisual is { } ice && !TerminatingOrDeleted(ice))
            return;

        var iceEntity = Spawn(IceVisualPrototype, Transform(args.Target).Coordinates);
        _transform.SetParent(iceEntity, Transform(iceEntity), args.Target);
        frozen.IceVisual = iceEntity;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<FreezeGunFrozenComponent>();
        while (query.MoveNext(out var uid, out var frozen))
        {
            if (frozen.EndTime > _timing.CurTime)
                continue;

            RemComp<FreezeGunFrozenComponent>(uid);
        }
    }

    private void OnFrozenRemove(Entity<FreezeGunFrozenComponent> entity, ref ComponentRemove args)
    {
        if (entity.Comp.IceVisual is { } visual && !TerminatingOrDeleted(visual))
            QueueDel(visual);
    }
}
