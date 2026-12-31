// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Security.Cryptography;
using Content.Server.Access.Systems;
using Content.Server.GameTicking;
using Content.Server.Roles.Jobs;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SS220.Banking;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private static readonly ProtoId<BankPayrollPrototype> PayrollPrototype = "Standard";
    private static readonly TimeSpan PayrollInterval = TimeSpan.FromMinutes(15);
    private readonly HashSet<NetUserId> _startingAssetsClaimed = [];

    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private JobSystem _jobs = default!;
    [Dependency] private IdCardSystem _idCards = default!;
    [Dependency] private InventorySystem _startingInventory = default!;
    [Dependency] private SharedStorageSystem _startingStorage = default!;

    private void InitializePersonalAccounts()
    {
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnEmployeeSpawn);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnPayrollRoundStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnStartingAssetsRoundRestart);
    }

    private void OnStartingAssetsRoundRestart(RoundRestartCleanupEvent ev) => _startingAssetsClaimed.Clear();

    private void OnPayrollRoundStarted(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound)
            return;

        // The real round begins after spawning the initial crew. Every employee shares this first payday.
        var anchor = _timing.CurTime + PayrollInterval;
        var ledgers = AllEntityQuery<StationBankLedgerComponent>();
        while (ledgers.MoveNext(out var ledger))
            ledger.NextPayroll = anchor;

        var employees = AllEntityQuery<PersonalBankAccountComponent>();
        while (employees.MoveNext(out var employee))
        {
            if (!employee.EmploymentEnded)
                employee.FirstPay = anchor;
        }
    }

    private void InitializeFunding(Entity<StationBankLedgerComponent> ledger)
    {
        var config = _prototypes.Index(PayrollPrototype);
        ledger.Comp.PayrollReserve = Math.Clamp(config.Reserve, 0, MaxBalance);
        var openingBudget = (int) ((long) ledger.Comp.PayrollReserve * Math.Clamp(config.StartingAssetsBudgetPercent, 0, 50) / 100);
        ledger.Comp.StartingAssetsRemaining = openingBudget;
        ledger.Comp.StartingAssetsPayrollFloor = openingBudget;
        ledger.Comp.CargoPermille = Math.Clamp(config.CargoPermille, 0, 1000);
        ledger.Comp.NextPayroll = _timing.CurTime + PayrollInterval;
        SystemAudit(ledger, BankOperation.Funding, "NT", "PAYROLL", ledger.Comp.PayrollReserve);
        foreach (var (id, value) in config.Grants)
        {
            if (!ledger.Comp.Accounts.TryGetValue(id, out var account) || account.Kind == BankAccountKind.Personal || account.NativeAccount != null)
                continue;

            account.Balance = Math.Clamp(value, 0, MaxBalance);
            if (account.Balance > 0)
                SystemAudit(ledger, BankOperation.Funding, "NT", account.Id, account.Balance, target: account);
        }
    }

    private void OnEmployeeSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId is null || !_minds.TryGetMind(ev.Mob, out var mindId, out var mind) || mind.UserId != ev.Player.UserId)
            return;

        if (!_jobs.MindTryGetJobId(mindId, out var job) || job is not { } jobId || jobId.Id != ev.JobId ||
            !HasComp<StationDataComponent>(ev.Station) || TerminatingOrDeleted(ev.Station))
            return;

        if (TryComp<PersonalBankAccountComponent>(mindId, out _))
            return;

        // The job is authoritative, and a new character must not retain an earlier employee's salary stream.
        var old = AllEntityQuery<PersonalBankAccountComponent>();
        while (old.MoveNext(out var employee))
        {
            if (employee.User == ev.Player.UserId)
                employee.EmploymentEnded = true;
        }

        if (IsSyntheticBankingActor(ev.Mob, jobId))
            return;

        var ledger = EnsureLedger(ev.Station);
        // Existing maps retain their original physical starting cash until a functioning bank is installed.
        // Once installed, a power failure must not switch the station back to the legacy economy.
        if (!ledger.Comp.BankingInstalled)
        {
            if (IsOnline(ev.Station))
                ledger.Comp.BankingInstalled = true;
            else
                GrantLegacyStartingAssets(ev.Player.UserId, jobId, ev.Mob);
        }

        if (ledger.Comp.Accounts.Count >= MaxAccounts)
            return;

        var id = GenerateAccountNumber();
        if (id == null)
            return;

        var pin = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture);
        var name = ev.Profile.Name;
        if (name.Length > 64)
            name = name[..64];

        var account = NewPersonalAccount(id, name, pin, automatic: true);
        ledger.Comp.Accounts.Add(id, account);
        var employeeAccount = AddComp<PersonalBankAccountComponent>(mindId);
        employeeAccount.Station = ev.Station;
        employeeAccount.AccountId = id;
        employeeAccount.Pin = pin;
        employeeAccount.User = ev.Player.UserId;
        // Joining just before payday must not yield a complete wage or support respawn farming.
        employeeAccount.FirstPay = _ticker.RunLevel == GameRunLevel.InRound
            ? _timing.CurTime + PayrollInterval
            : ledger.Comp.NextPayroll;
        if (_idCards.TryFindIdCard(ev.Mob, out var card))
            BindCard(ledger, account, card);

        Audit(ledger, ev.Station, ev.Mob, BankOperation.Create, account);
        if (ledger.Comp.BankingInstalled)
            GrantStartingAssets(ledger, ev.Player.UserId, jobId, account);
    }

    private bool IsSyntheticBankingActor(EntityUid actor, ProtoId<JobPrototype>? job)
    {
        return job?.Id is "Borg" or "StationAi" ||
               HasComp<BorgChassisComponent>(actor) ||
               HasComp<StationAiCoreComponent>(actor) ||
               HasComp<StationAiHeldComponent>(actor) ||
               HasComp<StationAiCustomizationComponent>(actor);
    }

    private void GrantLegacyStartingAssets(NetUserId user, ProtoId<JobPrototype> job, EntityUid mob)
    {
        // Both payment paths share the round-wide claim. A later installation or respawn cannot grant a second amount.
        if (!_startingAssetsClaimed.Add(user))
            return;

        var config = _prototypes.Index(PayrollPrototype);
        if (!config.LegacyStartingCash.TryGetValue(job, out var amount) || amount <= 0)
            return;

        // These are the old fixed cash loadouts, not a withdrawal from the future payroll reserve.
        var cash = _bankStacks.SpawnAtPosition(Math.Min(amount, 1000), "Credit", Transform(mob).Coordinates);
        if (_startingInventory.TryGetSlotEntity(mob, "back", out var backpack) &&
            TryComp<StorageComponent>(backpack, out var storage))
        {
            // Keep the entire allowance together; partial automatic merging must not strand the remainder.
            if (_startingStorage.CanInsert(backpack.Value, cash, out _, storage, ignoreStacks: true) &&
                _startingStorage.Insert(backpack.Value, cash, out _, storageComp: storage, playSound: false, stackAutomatically: false))
                return;
        }

        _hands.PickupOrDrop(mob, cash, suppressPickupSound: true);
    }

    private void GrantStartingAssets(Entity<StationBankLedgerComponent> ledger, NetUserId user, ProtoId<JobPrototype> job, BankAccount account)
    {
        // A round-wide user marker also covers new minds, transfers to another station, and a zero grant.
        if (!_startingAssetsClaimed.Add(user))
            return;

        var available = Math.Min(ledger.Comp.StartingAssetsRemaining,
            Math.Max(0, ledger.Comp.PayrollReserve - ledger.Comp.StartingAssetsPayrollFloor));
        if (available <= 0)
            return;

        var config = _prototypes.Index(PayrollPrototype);
        var isCargo = UsesCargoSalary(ledger.Comp, config, job);
        var cargoBudget = ledger.Comp.Accounts.TryGetValue("CARGO", out var cargo)
            ? Math.Max(0, GetAccountBalance(ledger, cargo))
            : 0;
        var nominal = GetBaseSalary(ledger.Comp, config, job, isCargo, cargoBudget);
        if (isCargo)
            nominal = Math.Max(nominal, Math.Clamp(config.StartingAssetsCargoMinimum, 0, MaxBalance));

        var percent = Math.Clamp(config.StartingAssetsPercent, 0, 500);
        var variation = Math.Clamp(config.StartingAssetsVariationPercent, 0, 100);
        var randomPercent = 100 + RandomNumberGenerator.GetInt32(-variation, variation + 1);
        var amount = (int) Math.Clamp((Math.Clamp(nominal, 0, MaxBalance) * percent * randomPercent + 5000) / 10000,
            0, Math.Min(available, MaxBalance - account.Balance));
        if (amount <= 0)
            return;

        ledger.Comp.StartingAssetsRemaining -= amount;
        ledger.Comp.PayrollReserve -= amount;
        account.Balance += amount;
        SystemAudit(ledger, BankOperation.StartingAssets, "PAYROLL", account.Id, amount, target: account);
    }

    private string? GenerateAccountNumber()
    {
        for (var attempt = 0; attempt < 64; attempt++)
        {
            var id = RandomNumberGenerator.GetInt32(0, 10000000).ToString("D7", CultureInfo.InvariantCulture);
            var ledgers = AllEntityQuery<StationBankLedgerComponent>();
            var exists = false;
            while (ledgers.MoveNext(out var ledger))
            {
                if (!ledger.Accounts.ContainsKey(id))
                    continue;

                exists = true;
                break;
            }

            if (!exists)
                return id;
        }

        return null;
    }

    private static BankAccount NewPersonalAccount(string id, string name, string pin, bool automatic = false)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, 10000, HashAlgorithmName.SHA256, 32);
        return new BankAccount(id, name, BankAccountKind.Personal, hash, salt, automatic);
    }

    /// <summary>
    /// Only the currently attached body of the original account owner can retrieve its memorized credentials.
    /// </summary>
    public string? GetPersonalBankBriefing(EntityUid actor, NetUserId user)
    {
        if (!TryResolveOwnAccount(actor, user, out _, out var employee, out _))
            return null;

        return Loc.GetString("bank-personal-memory", ("account", employee.AccountId), ("pin", employee.Pin));
    }

    private bool TryResolveOwnAccount(EntityUid actor, NetUserId user, out Entity<StationBankLedgerComponent> ledger,
        out PersonalBankAccountComponent employee, out BankAccount account)
    {
        ledger = default;
        employee = default!;
        account = default!;
        if (!_minds.TryGetMind(actor, out var mindId, out var mind) || mind.OwnedEntity != actor || mind.UserId != user)
            return false;

        if (!TryComp<PersonalBankAccountComponent>(mindId, out var personal) || personal.User != user)
            return false;

        _jobs.MindTryGetJobId(mindId, out var job);
        if (IsSyntheticBankingActor(actor, job))
            return false;

        if (!TryComp<StationBankLedgerComponent>(personal.Station, out var component) ||
            !component.Accounts.TryGetValue(personal.AccountId, out var resolved))
            return false;

        employee = personal;
        account = resolved;
        ledger = (personal.Station, component);
        return true;
    }

    private void BindCard(Entity<StationBankLedgerComponent> ledger, BankAccount account, EntityUid card)
    {
        var credential = EnsureComp<BankCardComponent>(card);
        credential.Station = ledger.Owner;
        credential.AccountId = account.Id;
        account.ActiveCard = card;
    }

    private bool TryResolveBankCard(EntityUid station, EntityUid card, out BankAccount account)
    {
        account = default!;
        return !TerminatingOrDeleted(card) && !EntityManager.IsQueuedForDeletion(card) &&
               _idCards.TryGetIdCard(card, out var id) && id.Owner == card &&
               TryComp<BankCardComponent>(card, out var credential) && credential.Station == station &&
               TryComp<StationBankLedgerComponent>(station, out var ledger) &&
               ledger.Accounts.TryGetValue(credential.AccountId, out account!) && account.ActiveCard == card;
    }

    private string RevokeManualCard(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor, string id)
    {
        if (!ledger.Comp.Accounts.TryGetValue(id, out var account) || account.Kind != BankAccountKind.Personal || account.Automatic)
            return "bank-claim-denied";

        if (account.ActiveCard == null)
            return "bank-no-change";

        account.ActiveCard = null;
        Audit(ledger, terminal, actor, BankOperation.RevokeCard, account);
        return "bank-operation-success";
    }

    private string VerifyPin(BankAccount account, string pin)
    {
        if (!ValidPin(pin) || account.PinHash == null || account.PinSalt == null)
            return "bank-pin-invalid";

        var now = _timing.CurTime;
        if (now < account.PinLockedUntil)
            return "bank-pin-locked";

        if (now < account.NextPinAttempt)
            return "bank-operation-wait";

        account.NextPinAttempt = now + TimeSpan.FromSeconds(1);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, account.PinSalt, 10000, HashAlgorithmName.SHA256, 32);
        if (CryptographicOperations.FixedTimeEquals(hash, account.PinHash))
        {
            account.FailedPins = 0;
            return "bank-operation-success";
        }

        if (++account.FailedPins < 5)
            return "bank-pin-invalid";

        account.FailedPins = 0;
        account.PinLockedUntil = now + TimeSpan.FromMinutes(2);
        return "bank-pin-locked";
    }

    private static void AppendAudit(Entity<StationBankLedgerComponent> ledger, BankAuditView entry, BankAccount? source, BankAccount? target)
    {
        var index = ledger.Comp.Audit.Count;
        ledger.Comp.Audit.Add(entry);
        source?.History.Add(index);
        if (target != source)
            target?.History.Add(index);
    }

    private void SystemAudit(Entity<StationBankLedgerComponent> ledger, BankOperation operation, string sourceId,
        string targetId, int amount, BankAccount? source = null, BankAccount? target = null, string? operatorName = null)
    {
        var actor = Loc.GetString(operatorName == null ? "bank-nt-source" : "bank-central-command");
        var sourceLabel = sourceId;
        var targetLabel = targetId;
        if (operation == BankOperation.Administration)
        {
            sourceLabel = Loc.GetString($"bank-policy-{sourceId}");
            var jobName = _prototypes.TryIndex<JobPrototype>(targetId, out var job) ? Loc.GetString(job.Name) : "";
            targetLabel = sourceId switch
            {
                "rate" => Loc.GetString("bank-policy-job-rate", ("job", jobName), ("rate", amount)),
                "reset-rate" => jobName,
                "multiplier" => Loc.GetString("bank-policy-percent", ("value", amount)),
                "cargo-permille" => Loc.GetString("bank-policy-permille", ("value", amount)),
                "pause" => Loc.GetString(amount == 1 ? "bank-policy-paused" : "bank-policy-resumed"),
                _ => ""
            };
        }
        var entry = new BankAuditView(ledger.Comp.Audit.Count + 1, _ticker.RoundDuration(), operation, actor,
            Loc.GetString("bank-system-terminal"), sourceLabel, targetLabel, operation == BankOperation.Administration ? 0 : amount);
        AppendAudit(ledger, entry, source, target);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Bank {ToPrettyString(ledger):station} {operation} by {operatorName ?? actor}: {sourceId} -> {targetId}, amount {amount}");
    }
}
