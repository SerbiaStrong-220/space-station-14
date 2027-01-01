// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Security.Cryptography;
using Content.Server.Administration.Logs;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.SS220.Banking.Components;
using Content.Server.Station.Systems;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Roles;
using Content.Shared.SS220.Banking;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem : EntitySystem
{
    public const int PageSize = 20;
    public const int MaxAccounts = 512;
    private const int MaxManualAccounts = 128;
    public const int MaxBalance = 1_000_000_000;
    private static readonly ProtoId<DepartmentPrototype> CommandDepartment = "Command";

    [Dependency] private StationSystem _station = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        InitializeNativeAccounts();
        InitializeConsole();
        InitializeServers();
        InitializePersonalAccounts();
        InitializePersonalTerminals();
    }

    /// <summary>
    /// Checks the installation and power of every candidate bank server, not the entire map.
    /// Several servers can serve one authoritative station ledger; none own account balances.
    /// </summary>
    public bool IsOnline(EntityUid station)
    {
        if (TerminatingOrDeleted(station) || EntityManager.IsQueuedForDeletion(station))
            return false;

        if (!HasComp<StationDataComponent>(station))
            return false;

        var servers = EntityQueryEnumerator<BankServerComponent, ApcPowerReceiverComponent, TransformComponent, DestructibleComponent>();
        while (servers.MoveNext(out var uid, out var server, out var power, out var transform, out var damage))
        {
            if (server.LifeStage >= ComponentLifeStage.Stopping || !IsBankEntityAvailable(uid))
                continue;

            if (!IsOperational(power, transform, damage))
                continue;

            if (_station.GetOwningStation(uid, transform) == station)
                return true;
        }

        return false;
    }

    private static bool IsOperational(ApcPowerReceiverComponent power, TransformComponent transform, DestructibleComponent damage)
    {
        if (!power.Powered || power.PowerDisabled)
            return false;

        return transform.Anchored && !damage.IsBroken;
    }

    private bool IsBankEntityAvailable(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    }

    private bool TryGetOnlineLedger(EntityUid? station, out Entity<StationBankLedgerComponent> ledger)
    {
        ledger = default;
        if (station is not { } uid || !IsOnline(uid))
            return false;

        if (!TryComp<StationBankLedgerComponent>(uid, out var component))
            return false;

        ledger = (uid, component);
        return true;
    }

    private Entity<StationBankLedgerComponent> EnsureLedger(EntityUid station)
    {
        if (TryComp<StationBankLedgerComponent>(station, out var existing))
        {
            EnsureNativeAccountLinks((station, existing));
            return (station, existing);
        }

        var ledger = AddComp<StationBankLedgerComponent>(station);
        ledger.Accounts.Add("STATION", new BankAccount("STATION", Loc.GetString("bank-account-station"), BankAccountKind.Station));

        ledger.Accounts.Add("COMMAND", new BankAccount("COMMAND", Loc.GetString(_prototypes.Index(CommandDepartment).Name), BankAccountKind.Department));
        EnsureNativeAccountLinks((station, ledger));
        InitializeFunding((station, ledger));
        return (station, ledger);
    }

    private static bool ValidId(string id)
    {
        if (id.Length is < 4 or > 16)
            return false;

        foreach (var ch in id)
        {
            if (!char.IsAsciiLetterOrDigit(ch))
                return false;
        }

        return true;
    }

    private static bool ValidName(string name)
    {
        if (name.Length is < 2 or > 64)
            return false;

        var hasAlphanumeric = false;
        foreach (var ch in name)
        {
            if (char.IsLetterOrDigit(ch))
                hasAlphanumeric = true;
            else if (ch is not (' ' or '-' or '\''))
                return false;
        }

        return hasAlphanumeric;
    }

    private static bool ValidPin(string pin)
    {
        if (pin.Length != BankingCredentials.PinDigits)
            return false;

        foreach (var ch in pin)
        {
            if (!char.IsAsciiDigit(ch))
                return false;
        }

        return true;
    }

    private string CreateAccount(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor,
        string id, string name, string pin)
    {
        name = name.Trim();
        if (!ValidId(id) || !ValidName(name))
            return "bank-invalid-account";

        if (!ValidPin(pin))
            return "bank-invalid-account";

        if (IsReservedAccountId(id) || ledger.Comp.Accounts.ContainsKey(id))
            return "bank-duplicate-account";

        if (ledger.Comp.Accounts.Count >= MaxAccounts || !HasManualAccountCapacity(ledger.Comp))
            return "bank-account-limit";

        var account = NewPersonalAccount(id.ToUpperInvariant(), name, pin);

        ledger.Comp.Accounts.Add(account.Id, account);
        Audit(ledger, terminal, actor, BankOperation.Create, account);

        return "bank-operation-success";
    }

    private static bool HasManualAccountCapacity(StationBankLedgerComponent ledger)
    {
        var manualCount = 0;
        foreach (var account in ledger.Accounts.Values)
        {
            if (account.Kind != BankAccountKind.Personal || account.Automatic)
                continue;

            if (++manualCount >= MaxManualAccounts)
                return false;
        }

        return true;
    }

    private string Transfer(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor,
        string sourceId, string targetId, int amount, BankOperation operation = BankOperation.Transfer)
    {
        if (amount <= 0 || amount > MaxBalance)
            return "bank-invalid-amount";

        if (!ledger.Comp.Accounts.TryGetValue(sourceId, out var source) ||
            !ledger.Comp.Accounts.TryGetValue(targetId, out var target))
            return "bank-account-missing";

        if (source == target)
            return "bank-same-account";

        if (source.Frozen || target.Frozen)
            return "bank-account-frozen";

        if (!TryGetAccountBalance(ledger, source, out var sourceBalance) || !TryGetAccountBalance(ledger, target, out var targetBalance))
            return "bank-account-missing";

        if (sourceBalance < amount)
            return "bank-insufficient-funds";

        if (targetBalance > MaxBalance - amount)
            return "bank-balance-limit";

        if (!TryMoveAccountFunds(ledger, source, target, sourceBalance, targetBalance, amount))
            return "bank-invalid-operation";

        Audit(ledger, terminal, actor, operation, source, target, amount);

        return "bank-operation-success";
    }

    private string SetFrozen(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor,
        string id, bool frozen)
    {
        if (!ledger.Comp.Accounts.TryGetValue(id, out var account))
            return "bank-account-missing";

        if (account.Frozen == frozen)
            return "bank-no-change";

        account.Frozen = frozen;
        Audit(ledger, terminal, actor, frozen ? BankOperation.Freeze : BankOperation.Unfreeze, account);

        return "bank-operation-success";
    }

    private void Audit(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor,
        BankOperation operation, BankAccount? source = null, BankAccount? target = null, int amount = 0,
        string? reference = null, string? targetReference = null)
    {
        var index = ledger.Comp.Audit.Count;
        var entry = new BankAuditView(index + 1, _ticker.RoundDuration(), operation,
            Identity.Name(actor, EntityManager), MetaData(terminal).EntityName,
            source?.Id ?? reference ?? "", target?.Id ?? targetReference ?? "", amount);

        AppendAudit(ledger, entry, source, target);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(actor):actor} performed bank operation {operation} on {ToPrettyString(ledger):station} at {ToPrettyString(terminal):terminal}: {entry.Source} -> {entry.Target}, amount {amount}");
    }
}
