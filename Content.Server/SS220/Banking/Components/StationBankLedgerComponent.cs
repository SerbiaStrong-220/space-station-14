// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;
using Content.Shared.SS220.Banking;

namespace Content.Server.SS220.Banking.Components;

/// <summary>
/// A round-lifetime ledger owned by the station, not by any physical server.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class StationBankLedgerComponent : Component
{
    public Dictionary<string, BankAccount> Accounts = new(StringComparer.OrdinalIgnoreCase);
    public List<BankAuditView> Audit = [];
}

/// <summary>
/// Server-only account record; its history references entries in the station ledger.
/// </summary>
public sealed class BankAccount(string id, string name, BankAccountKind kind, byte[]? pinHash = null, byte[]? pinSalt = null)
{
    public readonly string Id = id;
    public readonly string Name = name;
    public readonly BankAccountKind Kind = kind;
    public readonly byte[]? PinHash = pinHash;
    public readonly byte[]? PinSalt = pinSalt;
    public readonly List<int> History = [];
    public int Balance;
    public bool Frozen;
}
