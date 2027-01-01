// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.PDA;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Content.Shared.SS220.Access;
using Content.Shared.Storage;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardSystem
{
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private INetManager _walletNetManager = default!;

    private void InitializeWalletId()
    {
        SubscribeLocalEvent<WalletIdComponent, GetAdditionalAccessEvent>(OnGetWalletAccess);
        SubscribeLocalEvent<WalletIdComponent, MapInitEvent>(OnWalletMapInit);
        SubscribeLocalEvent<WalletIdComponent, AfterAutoHandleStateEvent>(OnWalletState);
        SubscribeLocalEvent<IdCardComponent, ComponentStartup>(OnWalletIdCardStartup);
        SubscribeLocalEvent<IdCardComponent, ComponentShutdown>(OnWalletIdCardShutdown);
        SubscribeLocalEvent<WalletIdComponent, EntInsertedIntoContainerMessage>(OnWalletCardInserted);
        SubscribeLocalEvent<WalletIdComponent, EntRemovedFromContainerMessage>(OnWalletCardRemoved);
    }

    private void OnGetWalletAccess(Entity<WalletIdComponent> wallet, ref GetAdditionalAccessEvent args)
    {
        if (TryGetWalletId(wallet, out var card))
            args.Entities.Add(card.Owner);
    }

    private void OnWalletMapInit(Entity<WalletIdComponent> wallet, ref MapInitEvent args)
    {
        RefreshWalletSelection(wallet);
    }

    private void OnWalletState(Entity<WalletIdComponent> wallet, ref AfterAutoHandleStateEvent args)
    {
        RefreshCardContainerHolder(wallet);
    }

    private void OnWalletCardInserted(Entity<WalletIdComponent> wallet, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            RefreshWalletSelection(wallet);
    }

    private void OnWalletCardRemoved(Entity<WalletIdComponent> wallet, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            RefreshWalletSelection(wallet);
    }

    private void OnWalletIdCardStartup(Entity<IdCardComponent> card, ref ComponentStartup args)
    {
        RefreshWalletContainingCard(card);
    }

    private void OnWalletIdCardShutdown(Entity<IdCardComponent> card, ref ComponentShutdown args)
    {
        RefreshWalletContainingCard(card);
    }

    private void RefreshWalletContainingCard(EntityUid card)
    {
        var parent = Transform(card).ParentUid;
        if (TryComp<WalletIdComponent>(parent, out var wallet))
            RefreshWalletSelection((parent, wallet));
    }

    private void RefreshWalletSelection(Entity<WalletIdComponent> wallet)
    {
        if (TerminatingOrDeleted(wallet))
            return;

        if (_walletNetManager.IsServer)
        {
            var selected = FindFirstWalletCard(wallet);
            if (wallet.Comp.SelectedCard != selected)
            {
                wallet.Comp.SelectedCard = selected;
                Dirty(wallet);
            }
        }

        RefreshCardContainerHolder(wallet);
    }

    private EntityUid? FindFirstWalletCard(EntityUid wallet)
    {
        if (!TryComp<StorageComponent>(wallet, out var storage))
            return null;

        if (storage.Container == null)
            return null;

        foreach (var item in storage.Container.ContainedEntities)
        {
            if (!TryComp<IdCardComponent>(item, out var id))
                continue;

            if (id.LifeStage >= ComponentLifeStage.Stopping || TerminatingOrDeleted(item))
                continue;

            return item;
        }

        return null;
    }

    /// <summary>
    /// Refreshes the displayed identity and job of the holder after an ID changes in a PDA or wallet.
    /// </summary>
    public void RefreshCardContainerHolder(EntityUid container)
    {
        RefreshHolder(Transform(container).ParentUid);
    }

    private void RefreshCardHolder(EntityUid card)
    {
        var parent = Transform(card).ParentUid;
        if (HasComp<PdaComponent>(parent) || HasComp<WalletIdComponent>(parent))
            parent = Transform(parent).ParentUid;

        RefreshHolder(parent);
    }

    private void RefreshHolder(EntityUid holder)
    {
        if (HasComp<IdentityComponent>(holder))
            _identity.QueueIdentityUpdate(holder);

        if (HasComp<JobStatusComponent>(holder))
            _jobStatus.UpdateStatus(holder);
    }

    private bool TryGetWalletId(EntityUid wallet, out Entity<IdCardComponent> card)
    {
        card = default;
        if (!TryComp<WalletIdComponent>(wallet, out var walletId))
            return false;

        if (walletId.SelectedCard is not { } selected)
            return false;

        if (!TryComp<StorageComponent>(wallet, out var storage))
            return false;

        if (storage.Container == null || !storage.Container.Contains(selected))
            return false;

        if (!TryComp<IdCardComponent>(selected, out var id))
            return false;

        card = (selected, id);
        return true;
    }
}
