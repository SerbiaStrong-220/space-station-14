// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Roles;
using Content.Shared.SS220.Banking;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    /// <summary>
    /// Administrative diagnostics never include personal account credentials or transaction details.
    /// </summary>
    public string DescribeBankingStations()
    {
        var text = new StringBuilder();
        var stations = EntityQueryEnumerator<StationDataComponent>();
        while (stations.MoveNext(out var station, out _))
            text.AppendLine($"{station}: {Name(station)} | {Loc.GetString(IsOnline(station) ? "bank-online" : "bank-offline")}");

        return text.ToString();
    }

    public string DescribeBankingStation(EntityUid station)
    {
        if (!TryComp<StationDataComponent>(station, out _) || TerminatingOrDeleted(station))
            return Loc.GetString("bank-admin-invalid-station");

        if (!TryComp<StationBankLedgerComponent>(station, out var ledger))
            return Loc.GetString("bank-admin-uninitialized");

        var config = _prototypes.Index(PayrollPrototype);
        var text = new StringBuilder();
        text.AppendLine($"{station}: {Name(station)} | {Loc.GetString(IsOnline(station) ? "bank-online" : "bank-offline")}");
        text.AppendLine($"PAYROLL: {ledger.PayrollReserve}; paused={ledger.PayrollPaused}; multiplier={ledger.PayrollMultiplierPercent}%; cargo={ledger.CargoPermille}/1000; next={Math.Max(0, (ledger.NextPayroll - _timing.CurTime).TotalSeconds):F0}s");
        foreach (var account in ledger.Accounts.Values)
        {
            if (account.Kind != BankAccountKind.Personal)
                text.AppendLine($"{account.Id}: {account.Balance} ({Loc.GetString(account.Frozen ? "bank-frozen" : "bank-active")})");
        }

        if (TryComp<Content.Shared.Cargo.Components.StationBankAccountComponent>(station, out var cargo) &&
            _cargo.TryGetAccount((station, cargo), CargoBudget, out var funds))
            text.AppendLine($"CARGO-PROCUREMENT: {funds}");

        foreach (var (job, rate) in config.Salaries)
            text.AppendLine($"{job.Id}: {ledger.SalaryOverrides.GetValueOrDefault(job, rate)}");
        foreach (var job in config.CargoJobs)
            text.AppendLine($"{job.Id}: {(ledger.SalaryOverrides.TryGetValue(job, out var wage) ? wage.ToString() : "cargo fraction")}");
        foreach (var (job, rate) in ledger.SalaryOverrides)
        {
            if (!config.Salaries.ContainsKey(job) && !config.CargoJobs.Contains(job))
                text.AppendLine($"{job.Id}: {rate}");
        }

        return text.ToString();
    }

    public bool TrySetPayrollPolicy(EntityUid station, string policy, string jobId, int value, string operatorName)
    {
        if (!TryComp<StationDataComponent>(station, out _) || TerminatingOrDeleted(station))
            return false;

        var ledger = EnsureLedger(station);
        switch (policy)
        {
            case "rate" when value is >= 0 and <= 100000 && _prototypes.HasIndex<JobPrototype>(jobId):
                ledger.Comp.SalaryOverrides[new ProtoId<JobPrototype>(jobId)] = value;
                break;
            case "reset-rate" when _prototypes.HasIndex<JobPrototype>(jobId):
                ledger.Comp.SalaryOverrides.Remove(new ProtoId<JobPrototype>(jobId));
                break;
            case "multiplier" when value is >= 0 and <= 500:
                ledger.Comp.PayrollMultiplierPercent = value;
                break;
            case "cargo-permille" when value is >= 0 and <= 1000:
                ledger.Comp.CargoPermille = value;
                break;
            case "pause" when value is 0 or 1:
                ledger.Comp.PayrollPaused = value == 1;
                break;
            default:
                return false;
        }

        SystemAudit(ledger, BankOperation.Administration, policy, jobId, value, operatorName: operatorName);
        return true;
    }

    /// <summary>
    /// Explicit CC grant or reclamation. This cannot touch personal accounts or silently bypass frozen accounts.
    /// </summary>
    public bool TryAdjustOperatingBudget(EntityUid station, string target, int delta, string operatorName, string reason)
    {
        if (delta == 0 || !IsOnline(station))
            return false;

        var ledger = EnsureLedger(station);
        if (!TryGetBudget(ledger, target, out var account, out var current))
            return false;

        var result = (long) current + delta;
        if (result is < 0 or > MaxBalance)
            return false;

        SetBudget(ledger, account, (int) result);
        SystemAudit(ledger, BankOperation.Funding, delta > 0 ? "NT" : target, delta > 0 ? target : "NT", Math.Abs(delta),
            source: delta < 0 ? account : null, target: delta > 0 ? account : null, operatorName: operatorName + ": " + reason);
        RefreshStationConsoles(station);
        return true;
    }

    public bool TryTransferOperatingBudget(EntityUid station, string source, string target, int amount, string operatorName, string reason)
    {
        if (amount <= 0 || source.Equals(target, StringComparison.OrdinalIgnoreCase) || !IsOnline(station))
            return false;

        var ledger = EnsureLedger(station);
        if (!TryGetBudget(ledger, source, out var sourceAccount, out var sourceBalance) ||
            !TryGetBudget(ledger, target, out var targetAccount, out var targetBalance) ||
            amount > sourceBalance || amount > MaxBalance - targetBalance)
            return false;

        SetBudget(ledger, sourceAccount, sourceBalance - amount);
        SetBudget(ledger, targetAccount, targetBalance + amount);
        SystemAudit(ledger, BankOperation.Transfer, source, target, amount, sourceAccount, targetAccount, operatorName + ": " + reason);
        RefreshStationConsoles(station);
        return true;
    }

    private static bool TryGetBudget(Entity<StationBankLedgerComponent> ledger, string id, out BankAccount? account, out int balance)
    {
        account = null;
        balance = ledger.Comp.PayrollReserve;
        if (id.Equals("PAYROLL", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!ledger.Comp.Accounts.TryGetValue(id, out account) || account.Frozen || account.Kind == BankAccountKind.Personal)
            return false;

        balance = account.Balance;
        return true;
    }

    private static void SetBudget(Entity<StationBankLedgerComponent> ledger, BankAccount? account, int value)
    {
        if (account == null)
            ledger.Comp.PayrollReserve = value;
        else
            account.Balance = value;
    }
}
