// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Components;
using Content.Server.SS220.Banking.Events;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Database;
using Content.Shared.SS220.Banking;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private static readonly (string LedgerId, ProtoId<CargoAccountPrototype> NativeId)[] NativeAccounts =
    [
        ("CARGO", "Cargo"),
        ("ENGINEERING", "Engineering"),
        ("MEDICAL", "Medical"),
        ("SCIENCE", "Science"),
        ("SECURITY", "Security"),
        ("CIVILIAN", "Service")
    ];

    private readonly HashSet<EntityUid> _nativeBalanceChanges = [];
    private readonly Dictionary<(EntityUid Station, ProtoId<CargoAccountPrototype> Account), long> _rejectedNativeRevenue = [];

    private static bool IsReservedAccountId(string id)
    {
        if (id.Equals("STATION", StringComparison.OrdinalIgnoreCase) || id.Equals("COMMAND", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("PAYROLL", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var (ledgerId, nativeId) in NativeAccounts)
        {
            if (id.Equals(ledgerId, StringComparison.OrdinalIgnoreCase) || id.Equals(nativeId.Id, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void InitializeNativeAccounts()
    {
        SubscribeLocalEvent<BankBalanceUpdatedEvent>(OnNativeBalanceUpdated);
        SubscribeLocalEvent<StationBankLedgerComponent, NativeBudgetUseAttemptEvent>(OnNativeBudgetUseAttempt);
        SubscribeLocalEvent<StationBankLedgerComponent, NativeBudgetOperationCompletedEvent>(OnNativeBudgetOperationCompleted);
        SubscribeLocalEvent<StationBankLedgerComponent, NativeBankBalanceLimitEvent>(OnNativeBankBalanceLimit);
        SubscribeLocalEvent<StationBankLedgerComponent, NativeBankRevenueRejectedEvent>(OnNativeBankRevenueRejected);
        SubscribeLocalEvent<StationBankAccountComponent, ComponentStartup>(OnNativeAccountStartup);
    }

    private void OnNativeBankBalanceLimit(Entity<StationBankLedgerComponent> ledger, ref NativeBankBalanceLimitEvent args)
    {
        if (ledger.Comp.BankingInstalled)
            args.MaximumBalance = MaxBalance;
    }

    private void OnNativeBankRevenueRejected(Entity<StationBankLedgerComponent> ledger, ref NativeBankRevenueRejectedEvent args)
    {
        if (!ledger.Comp.BankingInstalled || args.Amount <= 0)
            return;

        args.Handled = true;
        var key = (ledger.Owner, args.Account);
        var previous = _rejectedNativeRevenue.GetValueOrDefault(key);
        _rejectedNativeRevenue[key] = previous > long.MaxValue - args.Amount ? long.MaxValue : previous + args.Amount;
        _nativeBalanceChanges.Add(ledger.Owner);
    }

    private void FlushRejectedNativeRevenue()
    {
        foreach (var ((station, accountId), amount) in _rejectedNativeRevenue)
        {
            if (TerminatingOrDeleted(station) || !TryComp<StationBankLedgerComponent>(station, out var ledger))
                continue;

            var bank = (station, ledger);
            var account = FindLinkedAccount(bank, accountId);
            var rejected = (int) Math.Min(amount, int.MaxValue);
            SystemAudit(bank, BankOperation.NativeRevenueRejected, Loc.GetString("bank-native-revenue"),
                account?.Id ?? accountId.Id, rejected, target: account);
            if (amount > int.MaxValue)
                _adminLog.Add(LogType.Action, LogImpact.Medium,
                    $"Native bank account {accountId} on {ToPrettyString(station)} rejected {amount} credits in this batch (ledger amount capped at {int.MaxValue}).");
        }

        _rejectedNativeRevenue.Clear();
    }

    private void OnNativeBudgetUseAttempt(Entity<StationBankLedgerComponent> ledger, ref NativeBudgetUseAttemptEvent args)
    {
        if (!ledger.Comp.BankingInstalled)
            return;

        if (!IsOnline(ledger.Owner))
        {
            args.Rejection = "bank-offline-short";
            return;
        }

        if (args.CreditAmount > 0 && args.Target is { } target &&
            _cargo.TryGetAccount(ledger.Owner, target, out var balance) && (long) balance + args.CreditAmount > MaxBalance)
        {
            args.Rejection = "bank-balance-limit";
            return;
        }

        foreach (var (id, nativeId) in NativeAccounts)
        {
            if (nativeId != args.Source && nativeId != args.Target)
                continue;

            if (ledger.Comp.Accounts.TryGetValue(id, out var account) && account.Frozen)
            {
                args.Rejection = "bank-account-frozen";
                return;
            }
        }
    }

    private void OnNativeBudgetOperationCompleted(Entity<StationBankLedgerComponent> ledger, ref NativeBudgetOperationCompletedEvent args)
    {
        EnsureNativeAccountLinks(ledger);
        var source = FindLinkedAccount(ledger, args.Source);
        var target = FindLinkedAccount(ledger, args.Target);
        Audit(ledger, args.Terminal, args.Actor, args.Operation, source, target, args.Amount,
            reference: args.SourceLabel ?? args.Source?.Id,
            targetReference: args.TargetLabel ?? args.Target?.Id);
    }

    private static BankAccount? FindLinkedAccount(Entity<StationBankLedgerComponent> ledger, ProtoId<CargoAccountPrototype>? native)
    {
        if (native == null)
            return null;

        foreach (var (id, nativeId) in NativeAccounts)
        {
            if (nativeId == native && ledger.Comp.Accounts.TryGetValue(id, out var account))
                return account;
        }

        return null;
    }

    private void OnNativeAccountStartup(Entity<StationBankAccountComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<StationBankLedgerComponent>(ent, out var ledger))
            EnsureNativeAccountLinks((ent.Owner, ledger));
    }

    private void EnsureNativeAccountLinks(Entity<StationBankLedgerComponent> ledger)
    {
        if (!TryComp<StationBankAccountComponent>(ledger, out var native))
            return;

        foreach (var (id, nativeId) in NativeAccounts)
        {
            if (ledger.Comp.Accounts.ContainsKey(id) || !_cargo.TryGetAccount((ledger.Owner, native), nativeId, out _))
                continue;

            var name = Loc.GetString(_prototypes.Index(nativeId).Name);
            ledger.Comp.Accounts.Add(id, new BankAccount(id, name, BankAccountKind.Department, nativeAccount: nativeId));
        }
    }

    private void OnNativeBalanceUpdated(ref BankBalanceUpdatedEvent args)
    {
        if (HasComp<StationBankLedgerComponent>(args.Station))
            _nativeBalanceChanges.Add(args.Station);
    }

    private void RefreshNativeBalances()
    {
        FlushRejectedNativeRevenue();
        foreach (var station in _nativeBalanceChanges)
        {
            if (TerminatingOrDeleted(station) || !TryComp<StationBankLedgerComponent>(station, out var ledger))
                continue;

            EnsureNativeAccountLinks((station, ledger));
            QueueStationRefresh(station);
        }

        _nativeBalanceChanges.Clear();
    }

    private bool TryGetAccountBalance(Entity<StationBankLedgerComponent> ledger, BankAccount account, out int balance)
    {
        if (account.NativeAccount is not { } nativeId)
        {
            balance = account.Balance;
            return true;
        }

        balance = 0;
        return TryComp<StationBankAccountComponent>(ledger, out var native) &&
               _cargo.TryGetAccount((ledger.Owner, native), nativeId, out balance);
    }

    private int GetAccountBalance(Entity<StationBankLedgerComponent> ledger, BankAccount account)
    {
        return TryGetAccountBalance(ledger, account, out var balance) ? balance : 0;
    }

    private BankAccountView CreateAccountView(Entity<StationBankLedgerComponent> ledger, BankAccount account)
    {
        var available = TryGetAccountBalance(ledger, account, out var balance);
        return new BankAccountView(account.Id, account.Name, account.Kind, balance, account.Frozen || !available);
    }

    private bool TryAdjustAccountBalance(Entity<StationBankLedgerComponent> ledger, BankAccount? account, int delta)
    {
        var current = ledger.Comp.PayrollReserve;
        if (account != null && !TryGetAccountBalance(ledger, account, out current))
            return false;

        var result = (long) current + delta;
        // A pre-existing native debt is legitimate. Credits may reduce it, but banking debits cannot deepen it.
        if (delta > 0 && result > MaxBalance || delta < 0 && result < 0 || result < int.MinValue)
            return false;

        if (account?.NativeAccount is { } nativeId)
            return TryComp<StationBankAccountComponent>(ledger, out var native) &&
                   _cargo.TryAdjustBankAccount((ledger.Owner, native), nativeId, delta);

        SetLocalFunds(ledger, account, (int) result);
        return true;
    }

    private static void SetLocalFunds(Entity<StationBankLedgerComponent> ledger, BankAccount? account, int balance)
    {
        if (account == null)
            ledger.Comp.PayrollReserve = balance;
        else
            account.Balance = balance;
    }

    /// <summary>
    /// Commits prevalidated account movement using the native supply service for linked balances.
    /// Two linked accounts produce one native balance event after both changes; mixed movement updates local funds first.
    /// </summary>
    private bool TryMoveAccountFunds(Entity<StationBankLedgerComponent> ledger, BankAccount? source, BankAccount? target,
        int sourceBalance, int targetBalance, int amount)
    {
        var nativeSource = source?.NativeAccount;
        var nativeTarget = target?.NativeAccount;
        if (nativeSource == null && nativeTarget == null)
        {
            SetLocalFunds(ledger, source, sourceBalance - amount);
            SetLocalFunds(ledger, target, targetBalance + amount);
            return true;
        }

        if (!TryComp<StationBankAccountComponent>(ledger, out var native))
            return false;

        if (nativeSource is { } from && nativeTarget is { } to)
        {
            // The native API applies the entire distribution before dirtying and emitting its balance event.
            return _cargo.TryApplyBankDeltas((ledger.Owner, native),
                new Dictionary<ProtoId<CargoAccountPrototype>, long> { [from] = -amount, [to] = amount });
        }

        if (nativeSource is { } debit)
        {
            SetLocalFunds(ledger, target, targetBalance + amount);
            if (_cargo.TryAdjustBankAccount((ledger.Owner, native), debit, -amount))
                return true;

            SetLocalFunds(ledger, target, targetBalance);
            return false;
        }

        SetLocalFunds(ledger, source, sourceBalance - amount);
        if (nativeTarget is { } credit && _cargo.TryAdjustBankAccount((ledger.Owner, native), credit, amount))
            return true;

        SetLocalFunds(ledger, source, sourceBalance);
        return false;
    }
}
