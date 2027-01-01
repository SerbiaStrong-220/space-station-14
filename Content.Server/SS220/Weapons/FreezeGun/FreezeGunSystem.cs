// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Server.SS220.Frozen;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.SS220.Weapons.FreezeGun;
using Content.Shared.SS220.Weapons.GunKnowledgeRequirement;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Server.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedGunKnowledgeRequirementSystem _knowledge = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private FrozenSystem _frozen = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeUi();

        SubscribeLocalEvent<FreezeGunComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<FreezeGunComponent, AmmoShotEvent>(OnShot);
        SubscribeLocalEvent<FreezeGunProjectileComponent, ProjectileHitEvent>(OnProjectileHit);
    }

    private void OnInit(Entity<FreezeGunComponent> gun, ref ComponentInit args)
    {
        var seconds = Math.Clamp((int) gun.Comp.FreezeDuration.TotalSeconds,
            FreezeGunComponent.MinDurationSeconds, FreezeGunComponent.MaxDurationSeconds);
        gun.Comp.FreezeDuration = TimeSpan.FromSeconds(seconds);
    }

    private void OnShot(Entity<FreezeGunComponent> gun, ref AmmoShotEvent args)
    {
        foreach (var projectile in args.FiredProjectiles)
        {
            if (TryComp<FreezeGunProjectileComponent>(projectile, out var freeze))
                freeze.FreezeDuration = gun.Comp.FreezeDuration;
        }
    }

    private void OnProjectileHit(Entity<FreezeGunProjectileComponent> projectile, ref ProjectileHitEvent args)
    {
        var duration = projectile.Comp.FreezeDuration;
        if (!HasComp<MobStateComponent>(args.Target) || !_frozen.TryFreeze(args.Target, duration))
            return;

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
    }
}
