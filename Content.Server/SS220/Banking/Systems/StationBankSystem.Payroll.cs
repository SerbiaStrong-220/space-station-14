// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.SS220.Banking;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    [Dependency] private CargoSystem _cargo = default!;
    private TimeSpan _nextBankMaintenance;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextBankMaintenance)
            return;

        _nextBankMaintenance = now + TimeSpan.FromSeconds(1);
        MaintainPersonalSessions();
        RefreshNativeBalances();
        FlushStationRefreshes();
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        var ledgers = EntityQueryEnumerator<StationBankLedgerComponent>();
        while (ledgers.MoveNext(out var station, out var ledger))
        {
            if (now < ledger.NextPayroll)
                continue;

            // No backfill on lag, pause, or loss of the bank server.
            var intervals = (now - ledger.NextPayroll).Ticks / PayrollInterval.Ticks + 1;
            ledger.NextPayroll += TimeSpan.FromTicks(intervals * PayrollInterval.Ticks);
            if (ledger.PayrollPaused || !IsOnline(station))
            {
                SystemAudit((station, ledger), BankOperation.PayrollSkipped, "PAYROLL", ledger.PayrollPaused ? "PAUSED" : "OFFLINE", 0);
                continue;
            }

            RunPayroll((station, ledger), now);
        }
    }

    private void RunPayroll(Entity<StationBankLedgerComponent> ledger, TimeSpan now)
    {
        var config = _prototypes.Index(PayrollPrototype);
        var normal = new List<PayrollEntry>();
        var cargo = new List<PayrollEntry>();
        var cargoBudget = 0;
        ledger.Comp.Accounts.TryGetValue("CARGO", out var cargoAccount);
        var hasCargo = cargoAccount is { Frozen: false } && TryGetAccountBalance(ledger, cargoAccount, out cargoBudget);
        cargoBudget = Math.Max(0, cargoBudget);
        var seenUsers = new HashSet<Robust.Shared.Network.NetUserId>();
        var employees = AllEntityQuery<PersonalBankAccountComponent, MindComponent>();
        while (employees.MoveNext(out var mindId, out var employee, out var mind))
        {
            if (employee.Station != ledger.Owner || employee.EmploymentEnded || now < employee.FirstPay)
                continue;

            if (!IsActiveEmployee(mindId, mind, employee) || !_jobs.MindTryGetJobId(mindId, out var currentJob) ||
                currentJob is not { } job)
                continue;

            if (IsSyntheticBankingActor(mind.OwnedEntity!.Value, job))
                continue;

            if (!seenUsers.Add(employee.User) || !ledger.Comp.Accounts.TryGetValue(employee.AccountId, out var account) || account.Frozen)
                continue;

            // Pay the current authoritative mind job. An edited physical ID title cannot change salary.
            var isCargo = UsesCargoSalary(ledger.Comp, config, job);
            var nominal = GetBaseSalary(ledger.Comp, config, job, isCargo, cargoBudget);
            var amount = (int) Math.Clamp(nominal * ledger.Comp.PayrollMultiplierPercent / 100, 0, MaxBalance - account.Balance);
            if (amount <= 0)
                continue;

            (isCargo ? cargo : normal).Add(new PayrollEntry(account, mind.OwnedEntity!.Value, amount));
        }

        // The entire batch is computed from each source's original balance. Insufficient funds are shared proportionally.
        var normalTotal = AllocatePayroll(normal, ledger.Comp.PayrollReserve);
        var cargoTotal = AllocatePayroll(cargo, cargoBudget);
        if (cargoTotal > 0 && (!hasCargo || !TryAdjustAccountBalance(ledger, cargoAccount, -cargoTotal)))
            cargo.Clear();

        ledger.Comp.PayrollReserve -= normalTotal;
        CreditPayroll(ledger, normal, "PAYROLL");
        CreditPayroll(ledger, cargo, "CARGO", cargoAccount);
        QueueStationRefresh(ledger.Owner);
    }

    private static bool UsesCargoSalary(StationBankLedgerComponent ledger, BankPayrollPrototype config, ProtoId<JobPrototype> job)
    {
        return config.CargoJobs.Contains(job) && !ledger.SalaryOverrides.ContainsKey(job);
    }

    private static long GetBaseSalary(StationBankLedgerComponent ledger, BankPayrollPrototype config,
        ProtoId<JobPrototype> job, bool isCargo, int cargoBudget)
    {
        return isCargo
            ? (long) cargoBudget * ledger.CargoPermille / 1000
            : ledger.SalaryOverrides.GetValueOrDefault(job, config.Salaries.GetValueOrDefault(job));
    }

    private bool IsActiveEmployee(EntityUid mindId, MindComponent mind, PersonalBankAccountComponent employee)
    {
        if (TerminatingOrDeleted(mindId) || mind.UserId != employee.User || mind.VisitingEntity != null ||
            mind.OwnedEntity is not { } body || !TryComp<ActorComponent>(body, out var actor) ||
            actor.PlayerSession.UserId != employee.User || !TryComp<MobStateComponent>(body, out var state))
            return false;

        // Connected living/critical crew only; disconnect, ghost and abandoned bodies cannot collect wages.
        return state.CurrentState is MobState.Alive or MobState.Critical &&
               _minds.TryGetMind(body, out var currentMind, out _) && currentMind == mindId;
    }

    private static int AllocatePayroll(List<PayrollEntry> entries, int budget)
    {
        var total = 0L;
        foreach (var entry in entries)
            total += entry.Amount;

        if (total <= budget)
            return (int) total;

        var distributed = 0;
        var remainders = new List<(PayrollEntry Entry, long Remainder)>(entries.Count);
        foreach (var entry in entries)
        {
            var weighted = (long) entry.Amount * budget;
            entry.Amount = (int) (weighted / total);
            distributed += entry.Amount;
            remainders.Add((entry, weighted % total));
        }

        // The integer remainder is smaller than the employee count. Distribute it to the largest
        // fractional shares so a depleted reserve cannot retain a permanently unpaid balance.
        remainders.Sort((left, right) =>
        {
            var order = right.Remainder.CompareTo(left.Remainder);
            return order != 0 ? order : StringComparer.Ordinal.Compare(left.Entry.Account.Id, right.Entry.Account.Id);
        });
        for (var i = 0; distributed < budget && i < remainders.Count; i++, distributed++)
            remainders[i].Entry.Amount++;

        return distributed;
    }

    private void CreditPayroll(Entity<StationBankLedgerComponent> ledger, List<PayrollEntry> entries, string source, BankAccount? sourceAccount = null)
    {
        foreach (var entry in entries)
        {
            if (entry.Amount == 0)
                continue;

            entry.Account.Balance += entry.Amount;
            SystemAudit(ledger, BankOperation.Salary, source, entry.Account.Id, entry.Amount, source: sourceAccount, target: entry.Account);
            _popup.PopupEntity(Loc.GetString("bank-salary-paid", ("amount", entry.Amount)), entry.Body, entry.Body);
        }
    }

    private sealed class PayrollEntry(BankAccount account, EntityUid body, int amount)
    {
        public readonly BankAccount Account = account;
        public readonly EntityUid Body = body;
        public int Amount = amount;
    }
}
