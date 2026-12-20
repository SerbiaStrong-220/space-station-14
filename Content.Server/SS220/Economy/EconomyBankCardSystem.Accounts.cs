// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.GameTicking;
using Content.Shared.SS220.Economy;
using Content.Shared.Stacks;

namespace Content.Server.SS220.Economy;

public sealed partial class EconomyBankCardSystem
{
    [Dependency] private GameTicker _gameTicker = default!;

    private const int TransactionHistoryLimit = 20;

    /// <summary>
    /// Withdraw specified amount from accountId.
    /// </summary>
    /// <param name="accountId">AccountId to withdraw from.</param>
    /// <param name="amountToWithdraw">Amount to withdraw. If default — withdraw all.</param>
    /// <returns>True if withdrawal is a success.</returns>
    public bool CashWithdrawal(int accountId, out int withdrawnAmount, int amountToWithdraw = default)
    {
        withdrawnAmount = 0;

        if (amountToWithdraw < 0 || !TryGetAccount(accountId, out var account))
            return false;

        var balance = account.Balance;

        if (balance <= 0 || balance < amountToWithdraw)
            return false;

        if (amountToWithdraw == default)
            amountToWithdraw = balance;

        account.Balance -= amountToWithdraw;
        RecordTransaction(account, EconomyBankTransactionKind.CashWithdrawal, -amountToWithdraw);
        NotifyBalanceChanged(accountId);

        withdrawnAmount = amountToWithdraw;
        return true;
    }

    /// <summary>
    /// Withdraws cash and the ATM fee without overflowing or charging for an empty payout.
    /// </summary>
    public bool TryWithdrawCash(int accountId, int amount, bool emagged, out int cash)
    {
        cash = 0;
        if (amount <= 0 || !TryGetAccount(accountId, out var account) || amount > account.Balance)
            return false;

        var fee = emagged ? GetEmaggedTax(amount) : 0;
        var debit = (int)Math.Min((long)amount + fee, account.Balance);
        if (debit <= fee)
            return false;

        account.Balance -= debit;
        cash = debit - fee;
        RecordTransaction(account, EconomyBankTransactionKind.CashWithdrawal, -debit);
        NotifyBalanceChanged(accountId);
        return true;
    }

    public bool TryDepositCash(int accountId, Entity<StackComponent> cash)
    {
        var amount = cash.Comp.Count;
        if (amount <= 0 || cash.Comp.Unlimited || EntityManager.IsQueuedForDeletion(cash)
            || !TryGetAccount(accountId, out var account) || account.Balance < 0
            || amount > int.MaxValue - account.Balance)
        {
            return false;
        }

        account.Balance += amount;
        _stackSystem.SetCount((cash.Owner, cash.Comp), 0);
        RecordTransaction(account, EconomyBankTransactionKind.CashDeposit, amount);
        NotifyBalanceChanged(accountId);
        return true;
    }

    /// <summary>
    /// Validates both accounts before changing either balance.
    /// </summary>
    public bool TryTransfer(int payerId, int ownerId, int amount)
    {
        if (amount <= 0 || payerId == ownerId
            || !TryGetAccount(payerId, out var payer)
            || !TryGetAccount(ownerId, out var owner)
            || payer.Balance < amount || owner.Balance < 0
            || amount > int.MaxValue - owner.Balance)
        {
            return false;
        }

        payer.Balance -= amount;
        owner.Balance += amount;
        RecordTransaction(payer, EconomyBankTransactionKind.CardPayment, -amount, owner);
        RecordTransaction(owner, EconomyBankTransactionKind.CardPayment, amount, payer);
        NotifyBalanceChanged(payerId);
        NotifyBalanceChanged(ownerId);
        return true;
    }

    /// <summary>
    /// Creates BankAccount with specified unique accountId and startingBalance.
    /// If accountId already taken — returns BankAccount with this accountId.
    /// If accountId = default — creates new random accountId.
    /// </summary>
    public bool TryCreateAccount([NotNullWhen(true)] out BankAccount? account, int accountId = default, int startingBalance = 0)
    {
        account = null;
        if (startingBalance < 0)
            return false;

        // Keep the ledger in nullspace so removing a station does not remove its accounts.
        // The entity is deleted with the rest of the world on round restart.
        var bank = FindBankAccounts() ?? AddComp<EconomyBankAccountsComponent>(Spawn());
        var bankAccounts = bank.Accounts;
        if (accountId != default && bankAccounts.TryGetValue(accountId, out account))
            return true;

        if (accountId == default)
        {
            do
            {
                accountId = _random.Next(100000, 1000000);
            } while (bankAccounts.ContainsKey(accountId));
        }

        var accountPin = _random.Next((int)Math.Pow(10, PinCodeLength - 1), (int)Math.Pow(10, PinCodeLength));
        account = new BankAccount(accountId, accountPin, startingBalance);
        bankAccounts.Add(accountId, account);
        if (startingBalance > 0)
            RecordTransaction(account, EconomyBankTransactionKind.OpeningBalance, startingBalance);

        return true;
    }

    public bool TryGetAccount(int accountId, [NotNullWhen(true)] out BankAccount? account)
    {
        account = null;
        return accountId != default && FindBankAccounts()?.Accounts.TryGetValue(accountId, out account) == true;
    }

    public bool TryChangeBalance(int accountId, int amount)
    {
        if (amount < 0 || !TryGetAccount(accountId, out var account))
            return false;

        var change = amount - account.Balance;
        if (change == 0)
            return true;

        account.Balance = amount;
        RecordTransaction(account, EconomyBankTransactionKind.BalanceAdjustment, change);
        NotifyBalanceChanged(accountId);

        return true;
    }

    private void RecordTransaction(BankAccount account, EconomyBankTransactionKind kind, int amount, BankAccount? counterparty = null)
    {
        if (account.Transactions.Count >= TransactionHistoryLimit)
            account.Transactions.Dequeue();

        var other = counterparty?.AccountOwnerName ?? string.Empty;
        if (other.Length == 0 && counterparty != null)
            other = counterparty.AccountId.ToString();

        account.Transactions.Enqueue(new EconomyBankTransaction(kind, amount, _gameTicker.RoundDuration(), other));
    }

    private void NotifyBalanceChanged(int accountId)
    {
        var ev = new EconomyBalanceChangedEvent(accountId);
        RaiseLocalEvent(ref ev);
    }

    public static int GetEmaggedTax(int input)
    {
        return FlatEmaggedTax + (int)((long)input * PercentEmaggedTax / 100);
    }

    public IEnumerable<int> GetBankAccountIds()
    {
        return FindBankAccounts() is { } bank ? bank.Accounts.Keys : [];
    }

    private EconomyBankAccountsComponent? FindBankAccounts()
    {
        var query = AllEntityQuery<EconomyBankAccountsComponent>();
        return query.MoveNext(out _, out var bank) ? bank : null;
    }
}

[ByRefEvent]
public readonly record struct EconomyBalanceChangedEvent(int AccountId);
