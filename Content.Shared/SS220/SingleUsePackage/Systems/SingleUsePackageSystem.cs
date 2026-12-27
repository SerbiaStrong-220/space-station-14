// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.SS220.SingleUsePackage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.SingleUsePackage.Systems;

/// <summary>
/// Connects Openable's existing one-way interaction and appearance to a sealed reward container.
/// Rewards exist from MapInit and are released once without replacing or deleting the package entity.
/// </summary>
public sealed partial class SingleUsePackageSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SingleUsePackageComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SingleUsePackageComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SingleUsePackageComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<SingleUsePackageComponent, ContainerIsRemovingAttemptEvent>(OnRemoveAttempt);
        SubscribeLocalEvent<SingleUsePackageComponent, OpenableOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SingleUsePackageComponent, OpenableOpenedEvent>(OnOpened);
        SubscribeLocalEvent<SingleUsePackageComponent, DestructionEventArgs>(OnDestroyed);
    }

    private void OnInit(Entity<SingleUsePackageComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Container = _containers.EnsureContainer<Container>(ent, SingleUsePackageComponent.ContainerId);
    }

    /// <summary>
    /// Builds the complete initial contents atomically. Failed filling deletes only newly spawned rewards,
    /// leaving the package unfilled and impossible to open; a corrected configuration can be retried.
    /// </summary>
    private void OnMapInit(Entity<SingleUsePackageComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.Filled || ent.Comp.Released)
            return;

        if (!TryComp<OpenableComponent>(ent, out var openable))
            return;

        if (openable.Opened || ent.Comp.Container.ContainedEntities.Count != 0 || !TryFill(ent))
            Log.Error($"Could not initialize single-use package {ToPrettyString(ent)}.");
    }

    /// <summary>
    /// Authorizes only each newly created item, without using inventory size or stack-merge logic.
    /// Rolls back all newly spawned entities if any item fails validation or container insertion.
    /// </summary>
    private bool TryFill(Entity<SingleUsePackageComponent> ent)
    {
        var spawned = new List<EntityUid>();
        var succeeded = true;
        foreach (var prototype in ent.Comp.Contents)
        {
            var item = Spawn(prototype, Transform(ent).Coordinates);
            spawned.Add(item);
            if (!HasComp<ItemComponent>(item))
            {
                succeeded = false;
                break;
            }

            ent.Comp.InitializingItem = item;
            var inserted = _containers.Insert(item, ent.Comp.Container);
            ent.Comp.InitializingItem = null;
            if (!inserted)
            {
                succeeded = false;
                break;
            }
        }

        if (!succeeded)
        {
            foreach (var item in spawned)
                Del(item);

            return false;
        }

        ent.Comp.Filled = true;
        Dirty(ent);
        return true;
    }

    /// <summary>
    /// Only synchronous initial filling may insert; ordinary container and stack transfers cannot refill it.
    /// Authoritative state application must not be vetoed by local gameplay checks.
    /// </summary>
    private void OnInsertAttempt(Entity<SingleUsePackageComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (args.Container.ID == SingleUsePackageComponent.ContainerId &&
            (ent.Comp.Filled || ent.Comp.Released || ent.Comp.InitializingItem != args.EntityUid))
            args.Cancel();
    }

    /// <summary>
    /// Prevents retrieving contents through other container APIs before unwrapping.
    /// During state application the destination container may be updated before Released arrives;
    /// allow the authoritative transfer regardless of the locally cached package state.
    /// </summary>
    private void OnRemoveAttempt(Entity<SingleUsePackageComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (args.Container.ID == SingleUsePackageComponent.ContainerId && !ent.Comp.Released)
            args.Cancel();
    }

    /// <summary>Uses Openable's existing veto point to reject unfinished or already consumed packages.</summary>
    private void OnOpenAttempt(Entity<SingleUsePackageComponent> ent, ref OpenableOpenAttemptEvent args)
    {
        if (!ent.Comp.Filled || ent.Comp.Released)
            args.Cancelled = true;
    }

    /// <summary>Only the server moves rewards; the normal Openable system handles the predicted visual state.</summary>
    private void OnOpened(Entity<SingleUsePackageComponent> ent, ref OpenableOpenedEvent args)
    {
        if (_net.IsServer && ent.Comp.Filled && !ent.Comp.Released)
            ReleaseContents(ent, args.User);
    }

    private void OnDestroyed(Entity<SingleUsePackageComponent> ent, ref DestructionEventArgs args)
    {
        if (_net.IsServer && ent.Comp.Filled && !ent.Comp.Released)
            ReleaseContents(ent, null);
    }

    /// <summary>
    /// Releases the actual contained entities at the package's mover coordinates, then attempts pickup if a user
    /// opened it. Full/missing hands leave rewards on the floor. Marks release before events to prevent reentry.
    /// </summary>
    private void ReleaseContents(Entity<SingleUsePackageComponent> ent, EntityUid? user)
    {
        ent.Comp.Released = true;
        Dirty(ent);
        var destination = _transform.GetMoverCoordinates(ent);
        var contents = ent.Comp.Container.ContainedEntities.ToArray();
        foreach (var item in contents)
        {
            if (!_containers.Remove(item, ent.Comp.Container, force: true, destination: destination))
            {
                Log.Error($"Could not release {ToPrettyString(item)} from single-use package {ToPrettyString(ent)}.");
                continue;
            }

            if (user == null)
                continue;

            if (_hands.TryPickupAnyHand(user.Value, item))
                continue;

            _transform.DropNextTo(item, ent.Owner);
        }
    }
}
