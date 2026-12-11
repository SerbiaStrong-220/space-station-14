// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.SS220.Weapons.FreezeGun;
using Content.Shared.SS220.Weapons.GunKnowledgeRequirement;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedGunKnowledgeRequirementSystem _knowledge = default!;
    [Dependency] private AdminFrozenSystem _adminFrozen = default!;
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

        SubscribeLocalEvent<FreezeGunProjectileComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<FreezeGunFrozenComponent, ComponentShutdown>(OnFrozenShutdown);
    }

    private void OnProjectileHit(Entity<FreezeGunProjectileComponent> projectile, ref ProjectileHitEvent args)
    {
        // MobState covers organic mobs and most synthetic mobs; entities without it are skipped.
        if (!HasComp<MobStateComponent>(args.Target) || TerminatingOrDeleted(args.Target))
            return;

        if (!TryComp<ProjectileComponent>(projectile, out var projectileComp)
            || projectileComp.Weapon is not { } weapon
            || !TryComp<FreezeGunComponent>(weapon, out var gun))
        {
            return;
        }

        var durationSeconds = Math.Clamp(gun.FreezeDurationSeconds,
            FreezeGunComponent.MinDurationSeconds, FreezeGunComponent.MaxDurationSeconds);
        var frozen = EnsureComp<FreezeGunFrozenComponent>(args.Target);
        frozen.EndTime = _timing.CurTime + TimeSpan.FromSeconds(durationSeconds);
        _adminFrozen.FreezeAndMute(args.Target);

        if (args.Shooter is { } shooter)
        {
            _adminLog.Add(LogType.Stamina, LogImpact.Medium,
                $"{shooter:user} froze {args.Target:target} with {weapon:weapon} for {durationSeconds} seconds");
        }
        else
        {
            _adminLog.Add(LogType.Stamina, LogImpact.Medium,
                $"{args.Target:target} was frozen with {weapon:weapon} for {durationSeconds} seconds");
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
            if (frozen.EndTime > _timing.CurTime && HasComp<AdminFrozenComponent>(uid))
                continue;

            RemComp<AdminFrozenComponent>(uid);
            RemComp<FreezeGunFrozenComponent>(uid);
        }
    }

    private void OnFrozenShutdown(Entity<FreezeGunFrozenComponent> entity, ref ComponentShutdown args)
    {
        if (entity.Comp.IceVisual is { } visual && !TerminatingOrDeleted(visual))
            QueueDel(visual);
    }
}