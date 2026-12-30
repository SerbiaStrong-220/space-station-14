using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.HijackBeacon;
using Content.Shared.SS220.Banking;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.Cargo;

public abstract class SharedCargoSystem : EntitySystem
{
    [Dependency] protected readonly IGameTiming Timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationBankAccountComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<HijackBeaconSuccessEvent>(OnHijackSuccess);
    }

    private void OnMapInit(Entity<StationBankAccountComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextIncomeTime = Timing.CurTime + ent.Comp.IncomeDelay;
        Dirty(ent);
    }

    private void OnHijackSuccess(ref HijackBeaconSuccessEvent args)
    {
        var stationQuery = EntityQueryEnumerator<StationBankAccountComponent>();
        while (stationQuery.MoveNext(out var uid, out var comp))
        {
            foreach (var (account, cash) in comp.Accounts)
            {
                //SS220-station-economy begin
                // Fines may create native debt, but cannot wrap an exhausted balance back to credit.
                var fine = Math.Min(Math.Max(0L, args.Fine), (long) cash - int.MinValue);
                comp.Accounts[account] = (int) (cash - fine);
                args.Total = (int) Math.Min(int.MaxValue, (long) args.Total + fine);
                //SS220-station-economy end
            }

            var ev = new BankBalanceUpdatedEvent(uid, comp.Accounts);
            RaiseLocalEvent(uid, ref ev, true);
            Dirty(uid, comp);
        }
    }

    /// <summary>
    /// For a given station, retrieves the balance in a specific account.
    /// </summary>
    public int GetBalanceFromAccount(Entity<StationBankAccountComponent?> station, ProtoId<CargoAccountPrototype> account)
    {
        if (!Resolve(station, ref station.Comp))
            return 0;

        return station.Comp.Accounts.GetValueOrDefault(account);
    }

    /// <summary>
    /// For a station, creates a distribution between one the bank's account and the other accounts.
    /// The primary account receives the majority percentage listed on the bank account, with the remaining
    /// funds distributed to all accounts based on <see cref="StationBankAccountComponent.RevenueDistribution"/>
    /// </summary>
    public Dictionary<ProtoId<CargoAccountPrototype>, double> CreateAccountDistribution(Entity<StationBankAccountComponent> stationBank)
    {
        var distribution = new Dictionary<ProtoId<CargoAccountPrototype>, double>
        {
            { stationBank.Comp.PrimaryAccount, stationBank.Comp.PrimaryCut }
        };
        var remaining = 1.0 - stationBank.Comp.PrimaryCut;

        foreach (var (account, percentage) in stationBank.Comp.RevenueDistribution)
        {
            var existing = distribution.GetOrNew(account);
            distribution[account] = existing + remaining * percentage;
        }
        return distribution;
    }

    /// <summary>
    /// Returns information about the given bank account.
    /// </summary>
    /// <param name="station">Station to get bank account info from.</param>
    /// <param name="accountPrototypeId">Bank account prototype ID to get info for.</param>
    /// <param name="money">The amount of money in the account</param>
    /// <returns>Whether or not the bank account exists.</returns>
    public bool TryGetAccount(Entity<StationBankAccountComponent?> station, ProtoId<CargoAccountPrototype> accountPrototypeId, out int money)
    {
        money = 0;

        if (!Resolve(station, ref station.Comp))
            return false;

        return station.Comp.Accounts.TryGetValue(accountPrototypeId, out money);
    }

    /// <summary>
    /// Returns a readonly dictionary of all accounts and their money info.
    /// </summary>
    /// <param name="station">Station to get bank account info from.</param>
    /// <returns>Whether or not the bank account exists.</returns>
    public IReadOnlyDictionary<ProtoId<CargoAccountPrototype>, int> GetAccounts(Entity<StationBankAccountComponent?> station)
    {
        if (!Resolve(station, ref station.Comp))
            return new Dictionary<ProtoId<CargoAccountPrototype>, int>();

        return station.Comp.Accounts;
    }

    /// <summary>
    /// Attempts to adjust the money of a certain bank account.
    /// </summary>
    /// <param name="station">Station where the bank account is from</param>
    /// <param name="accountPrototypeId">the id of the bank account</param>
    /// <param name="money">how much money to set the account to</param>
    /// <param name="createAccount">Whether or not it should create the account if it doesn't exist.</param>
    /// <param name="dirty">Whether to mark the bank account component as dirty.</param>
    /// <returns>Whether or not setting the value succeeded.</returns>
    public bool TryAdjustBankAccount(
        Entity<StationBankAccountComponent?> station,
        ProtoId<CargoAccountPrototype> accountPrototypeId,
        int money,
        bool createAccount = false,
        bool dirty = true)
    {
        if (!Resolve(station, ref station.Comp))
            return false;

        var accounts = station.Comp.Accounts;

        //SS220-station-economy begin
        if (!accounts.TryGetValue(accountPrototypeId, out var current) && !createAccount)
            return false;

        var result = (long) current + money;
        if (result < int.MinValue || result > int.MaxValue || money > 0 && result > GetBankBalanceLimit(station))
            return false;

        accounts[accountPrototypeId] = (int) result;
        //SS220-station-economy end
        var ev = new BankBalanceUpdatedEvent(station, station.Comp.Accounts);
        RaiseLocalEvent(station, ref ev, true);

        if (!dirty)
            return true;

        Dirty(station);
        return true;
    }

    /// <summary>
    /// Attempts to set the money of a certain bank account.
    /// </summary>
    /// <param name="station">Station where the bank account is from</param>
    /// <param name="accountPrototypeId">the id of the bank account</param>
    /// <param name="money">how much money to set the account to</param>
    /// <param name="createAccount">Whether or not it should create the account if it doesn't exist.</param>
    /// <param name="dirty">Whether to mark the bank account component as dirty.</param>
    /// <returns>Whether or not setting the value succeeded.</returns>
    public bool TrySetBankAccount(
        Entity<StationBankAccountComponent?> station,
        ProtoId<CargoAccountPrototype> accountPrototypeId,
        int money,
        bool createAccount = false,
        bool dirty = true)
    {
        if (!Resolve(station, ref station.Comp))
            return false;

        var accounts = station.Comp.Accounts;

        //SS220-station-economy begin
        if (!accounts.TryGetValue(accountPrototypeId, out var current) && !createAccount)
            return false;

        if (money > current && money > GetBankBalanceLimit(station))
            return false;
        //SS220-station-economy end

        accounts[accountPrototypeId] = money;
        var ev = new BankBalanceUpdatedEvent(station, station.Comp.Accounts);
        RaiseLocalEvent(station, ref ev, true);

        if (!dirty)
            return true;

        Dirty(station);
        return true;
    }

    public void UpdateBankAccount(
        Entity<StationBankAccountComponent?> ent,
        int balanceAdded,
        ProtoId<CargoAccountPrototype> account,
        bool dirty = true)
    {
        UpdateBankAccount(
            ent,
            balanceAdded,
            new Dictionary<ProtoId<CargoAccountPrototype>, double> { {account, 1} },
            dirty: dirty);
    }

    /// <summary>
    /// Adds or removes funds from the <see cref="StationBankAccountComponent"/>.
    /// </summary>
    /// <param name="ent">The station.</param>
    /// <param name="balanceAdded">The amount of funds to add or remove.</param>
    /// <param name="accountDistribution">The distribution between individual <see cref="CargoAccountPrototype"/>.</param>
    /// <param name="dirty">Whether to mark the bank account component as dirty.</param>
    [PublicAPI]
    public void UpdateBankAccount(
        Entity<StationBankAccountComponent?> ent,
        int balanceAdded,
        Dictionary<ProtoId<CargoAccountPrototype>, double> accountDistribution,
        bool dirty = true)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        //SS220-station-economy begin
        var deltas = new Dictionary<ProtoId<CargoAccountPrototype>, long>();
        if (!TryAccumulateBankDeltas(deltas, balanceAdded, accountDistribution))
        {
            Log.Warning($"Invalid native bank distribution on {ToPrettyString(ent)} for {balanceAdded} credits.");
            return;
        }

        // Automatic positive revenue is permitted even if the bank is offline. Deposit as much as fits;
        // report the uncredited portion explicitly. Mixed debit/credit transfers must remain all-or-nothing.
        if (balanceAdded > 0 && IsPositiveBankRevenue(deltas))
        {
            var limit = GetBankBalanceLimit(ent);
            List<(ProtoId<CargoAccountPrototype> Account, long Amount)>? rejected = null;
            foreach (var (account, delta) in deltas)
            {
                if (!ent.Comp.Accounts.TryGetValue(account, out var current))
                {
                    Log.Warning($"Unknown native bank account {account} on {ToPrettyString(ent)}.");
                    return;
                }

                var accepted = Math.Min(delta, Math.Max(0L, (long) limit - current));
                if (accepted == delta)
                    continue;

                (rejected ??= []).Add((account, delta - accepted));
            }

            if (rejected != null)
            {
                foreach (var (account, amount) in rejected)
                    deltas[account] -= amount;
            }

            if (!TryApplyBankDeltas(ent, deltas, dirty))
                return;

            if (rejected != null)
            {
                foreach (var (account, amount) in rejected)
                {
                    var rejectedEvent = new NativeBankRevenueRejectedEvent(account, amount);
                    RaiseLocalEvent(ent, ref rejectedEvent);
                    if (!rejectedEvent.Handled)
                        Log.Warning($"Native bank account {account} on {ToPrettyString(ent)} reached its limit; {amount} credits were not credited.");
                }
            }

            return;
        }

        if (!TryApplyBankDeltas(ent, deltas, dirty))
            Log.Warning($"Rejected native bank transaction on {ToPrettyString(ent)} for {balanceAdded} credits.");
        //SS220-station-economy end
    }

    //SS220-station-economy begin
    private static bool IsPositiveBankRevenue(Dictionary<ProtoId<CargoAccountPrototype>, long> deltas)
    {
        foreach (var delta in deltas.Values)
        {
            if (delta < 0)
                return false;
        }

        return true;
    }

    protected int GetBankBalanceLimit(EntityUid station)
    {
        var ev = new NativeBankBalanceLimitEvent(int.MaxValue);
        RaiseLocalEvent(station, ref ev);
        return ev.MaximumBalance;
    }

    /// <summary>
    /// Adds one native distribution to a batch using the original per-account rounding rules.
    /// The caller discards the batch if any distribution fails validation.
    /// </summary>
    protected static bool TryAccumulateBankDeltas(Dictionary<ProtoId<CargoAccountPrototype>, long> deltas,
        int amount, Dictionary<ProtoId<CargoAccountPrototype>, double> distribution)
    {
        foreach (var (account, percent) in distribution)
        {
            var rounded = Math.Round(percent * amount);
            if (!double.IsFinite(rounded) || rounded < int.MinValue || rounded > int.MaxValue)
                return false;

            var delta = (long) rounded;
            var previous = deltas.GetValueOrDefault(account);
            if (delta > 0 && previous > long.MaxValue - delta || delta < 0 && previous < long.MinValue - delta)
                return false;

            deltas[account] = previous + delta;
        }

        return true;
    }

    /// <summary>
    /// Validates every account in a batch before changing any balances. Never silently clips a transfer or sale.
    /// Balances which already exceed the current limit may be reduced but not increased.
    /// </summary>
    public bool TryApplyBankDeltas(Entity<StationBankAccountComponent?> ent,
        IReadOnlyDictionary<ProtoId<CargoAccountPrototype>, long> deltas, bool dirty = true)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        var limit = GetBankBalanceLimit(ent);
        var changed = false;
        foreach (var (account, delta) in deltas)
        {
            if (!ent.Comp.Accounts.TryGetValue(account, out var current))
                return false;

            if (delta < (long) int.MinValue - current || delta > (long) int.MaxValue - current)
                return false;

            if (delta > 0 && (long) current + delta > limit)
                return false;

            changed |= delta != 0;
        }

        if (!changed)
            return true;

        foreach (var (account, delta) in deltas)
            ent.Comp.Accounts[account] = (int) (ent.Comp.Accounts[account] + delta);

        var ev = new BankBalanceUpdatedEvent(ent, ent.Comp.Accounts);
        RaiseLocalEvent(ent, ref ev, true);

        if (dirty)
            Dirty(ent);

        return true;
    }
    /// <summary>
    /// Rolls back a failed physical payout only if no intervening account mutation occurred.
    /// The original balance may exceed today's bank limit if it predates installation.
    /// </summary>
    protected bool TryRestoreBankBalanceAfterFailedPayout(Entity<StationBankAccountComponent?> station,
        ProtoId<CargoAccountPrototype> account, int originalBalance, int reservedAmount)
    {
        if (reservedAmount <= 0 || !Resolve(station, ref station.Comp))
            return false;

        if (!station.Comp.Accounts.TryGetValue(account, out var current) || current != (long) originalBalance - reservedAmount)
            return false;

        station.Comp.Accounts[account] = originalBalance;
        var ev = new BankBalanceUpdatedEvent(station, station.Comp.Accounts);
        RaiseLocalEvent(station, ref ev, true);
        Dirty(station);
        return true;
    }
    //SS220-station-economy end

    // SS220 Cargomoney command begin
    public void SetBankAccountBalance(
        Entity<StationBankAccountComponent?> ent,
        int balance,
        ProtoId<CargoAccountPrototype> account,
        bool dirty = true)
    {
        if (!TrySetBankAccount(ent, account, balance, dirty: dirty))
            Log.Warning($"Rejected native account balance {balance} for {account} on {ToPrettyString(ent)}.");
    }
    // SS220 Cargomoney command end
}

[NetSerializable, Serializable]
public enum CargoConsoleUiKey : byte
{
    Orders,
    Bounty,
    Shuttle,
    Telepad
}

[NetSerializable, Serializable]
public enum CargoPalletConsoleUiKey : byte
{
    Sale
}

[Serializable, NetSerializable]
public enum CargoTelepadState : byte
{
    Unpowered,
    Idle,
    Teleporting,
};

[Serializable, NetSerializable]
public enum CargoTelepadVisuals : byte
{
    State,
};
