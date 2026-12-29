// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SS220.Banking;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private BankCertificateSystem _certificates = default!;

    private string RedeemCertificate(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor,
        string accountId, NetEntity? certificate)
    {
        if (!TryGetEntity(certificate, out var item) || item is not { } uid)
            return "bank-certificate-missing";

        if (!_hands.TryGetActiveItem(actor, out var held) || held != uid)
            return "bank-certificate-missing";

        if (!ledger.Comp.Accounts.TryGetValue(accountId, out var account))
            return "bank-account-missing";

        if (account.Frozen)
            return "bank-account-frozen";

        var status = "bank-certificate-invalid";
        // The certificate service reserves the physical entity before invoking its single-use credit callback.
        _certificates.TryRedeemCertificate(uid, amount =>
        {
            if (account.Balance > MaxBalance - amount)
            {
                status = "bank-balance-limit";
                return false;
            }

            account.Balance += amount;
            Audit(ledger, terminal, actor, BankOperation.Redeem, target: account, amount: amount,
                reference: Loc.GetString("bank-paper-certificate"));
            status = "bank-operation-success";
            return true;
        });

        return status;
    }
}
