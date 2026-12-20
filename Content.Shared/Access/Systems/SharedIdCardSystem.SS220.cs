// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Components;
using Content.Shared.SS220.Access;
using Content.Shared.Storage;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedIdCardSystem
{
    private void InitializeWalletId()
    {
        SubscribeLocalEvent<WalletIdComponent, GetAdditionalAccessEvent>(OnGetWalletAccess);
    }

    private void OnGetWalletAccess(Entity<WalletIdComponent> wallet, ref GetAdditionalAccessEvent args)
    {
        if (TryGetWalletId(wallet, out var card))
            args.Entities.Add(card.Owner);
    }

    private bool TryGetWalletId(EntityUid wallet, out Entity<IdCardComponent> card)
    {
        if (HasComp<WalletIdComponent>(wallet) &&
            TryComp<StorageComponent>(wallet, out var storage) &&
            storage.Container is { } container)
        {
            foreach (var item in container.ContainedEntities)
            {
                if (!TryComp<IdCardComponent>(item, out var id))
                    continue;

                card = (item, id);
                return true;
            }
        }

        card = default;
        return false;
    }
}
