// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.PDA;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Containers;
using Content.Shared.SS220.Access;
using Content.Shared.Storage;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardSystem
{
    [Dependency] private IdentitySystem _identity = default!;
    private void InitializeWalletId()
    {
        SubscribeLocalEvent<WalletIdComponent, GetAdditionalAccessEvent>(OnGetWalletAccess);
        SubscribeLocalEvent<WalletIdComponent, EntInsertedIntoContainerMessage>(OnWalletCardInserted);
        SubscribeLocalEvent<WalletIdComponent, EntRemovedFromContainerMessage>(OnWalletCardRemoved);
    }

    private void OnGetWalletAccess(Entity<WalletIdComponent> wallet, ref GetAdditionalAccessEvent args)
    {
        if (TryGetWalletId(wallet, out var card))
            args.Entities.Add(card.Owner);
    }

    private void OnWalletCardInserted(Entity<WalletIdComponent> wallet, ref EntInsertedIntoContainerMessage args)
    {
        if (HasComp<IdCardComponent>(args.Entity))
            RefreshCardContainerHolder(wallet);
    }

    private void OnWalletCardRemoved(Entity<WalletIdComponent> wallet, ref EntRemovedFromContainerMessage args)
    {
        if (HasComp<IdCardComponent>(args.Entity))
            RefreshCardContainerHolder(wallet);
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
        if (!HasComp<WalletIdComponent>(wallet) ||
            !TryComp<StorageComponent>(wallet, out var storage) ||
            storage.Container is not { } container)
        {
            return false;
        }

        // Wallets can hold several cards. Use the same first card for identity, job and access.
        foreach (var item in container.ContainedEntities)
        {
            if (!TryComp<IdCardComponent>(item, out var id))
                continue;

            card = (item, id);
            return true;
        }

        return false;
    }
}
