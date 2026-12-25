// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Emoting;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Speech;
using Content.Shared.SS220.Telepathy;
using Content.Shared.Throwing;

namespace Content.Shared.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunFrozenSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private PullingSystem _pulling = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FreezeGunFrozenComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FreezeGunFrozenComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FreezeGunFrozenComponent, UpdateCanMoveEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, ChangeDirectionAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, SpeakAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, EmoteAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FreezeGunFrozenComponent, InteractionAttemptEvent>(OnInteraction);
        SubscribeLocalEvent<FreezeGunFrozenComponent, PullAttemptEvent>(OnPull);
        SubscribeLocalEvent<FreezeGunFrozenComponent, TelepathySendAttemptEvent>(OnTelepathy);
    }

    private void OnStartup(Entity<FreezeGunFrozenComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<PullableComponent>(ent, out var pullable))
            _pulling.TryStopPull(ent, pullable);

        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<FreezeGunFrozenComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnAttempt(EntityUid uid, FreezeGunFrozenComponent component, CancellableEntityEventArgs args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteraction(Entity<FreezeGunFrozenComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnPull(Entity<FreezeGunFrozenComponent> ent, ref PullAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnTelepathy(Entity<FreezeGunFrozenComponent> ent, ref TelepathySendAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
