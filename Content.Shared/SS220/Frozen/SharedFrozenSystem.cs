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

namespace Content.Shared.SS220.Frozen;

public abstract partial class SharedFrozenSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private PullingSystem _pulling = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FrozenComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FrozenComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FrozenComponent, UpdateCanMoveEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, ChangeDirectionAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, SpeakAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, EmoteAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<FrozenComponent, InteractionAttemptEvent>(OnInteraction);
        SubscribeLocalEvent<FrozenComponent, PullAttemptEvent>(OnPull);
        SubscribeLocalEvent<FrozenComponent, TelepathySendAttemptEvent>(OnTelepathy);
    }

    protected virtual void OnStartup(Entity<FrozenComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<PullableComponent>(ent, out var pullable))
            _pulling.TryStopPull(ent, pullable);

        _blocker.UpdateCanMove(ent);
    }

    protected virtual void OnShutdown(Entity<FrozenComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnAttempt(EntityUid uid, FrozenComponent component, CancellableEntityEventArgs args)
    {
        if (component.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnInteraction(Entity<FrozenComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnPull(Entity<FrozenComponent> ent, ref PullAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnTelepathy(Entity<FrozenComponent> ent, ref TelepathySendAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
