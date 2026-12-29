// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Banking;

public static class BankingCredentials
{
    public const int PinDigits = 4;
}

[Serializable, NetSerializable]
public enum BankingUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum BankAccountKind : byte
{
    Station,
    Department,
    Personal
}

[Serializable, NetSerializable]
public enum BankOperation : byte
{
    Create,
    Transfer,
    Freeze,
    Unfreeze,
    Print,
    Redeem,
    Deposit,
    Withdraw,
    Payment,
    Salary,
    Funding,
    CardReplacement,
    PayrollSkipped,
    Administration,
    RevokeCard,
    Purchase,
    StartingAssets
}

[Serializable, NetSerializable]
public enum BankPage : byte
{
    Accounts,
    History,
    Audit
}

[Serializable, NetSerializable]
public readonly record struct BankAccountView(string Id, string Name, BankAccountKind Kind, int Balance, bool Frozen);

[Serializable, NetSerializable]
public readonly record struct BankAuditView(int Number, TimeSpan Time, BankOperation Operation, string Actor, string Terminal,
    string Source, string Target, int Amount);

[Serializable, NetSerializable]
public sealed class BankPageRequest(BankPage page, int offset, string filter = "") : BoundUserInterfaceMessage
{
    public readonly BankPage Page = page;
    public readonly int Offset = offset;
    public readonly string Filter = filter;
}

[Serializable, NetSerializable]
public sealed class BankOperationRequest(int token, BankOperation operation, string source = "", string target = "",
    int amount = 0, string pin = "", NetEntity? certificate = null) : BoundUserInterfaceMessage
{
    public readonly int Token = token;
    public readonly BankOperation Operation = operation;
    public readonly string Source = source;
    public readonly string Target = target;
    public readonly int Amount = amount;
    public readonly string Pin = pin;
    public readonly NetEntity? Certificate = certificate;
}

[Serializable, NetSerializable]
public sealed class BankPageMessage(bool online, int token, BankPage page, int offset, int total,
    BankAccountView[] accounts, BankAuditView[] audit, string status) : BoundUserInterfaceMessage
{
    public readonly bool Online = online;
    public readonly int Token = token;
    public readonly BankPage Page = page;
    public readonly int Offset = offset;
    public readonly int Total = total;
    public readonly BankAccountView[] Accounts = accounts;
    public readonly BankAuditView[] Audit = audit;
    public readonly string Status = status;
}

[Serializable, NetSerializable]
public enum BankServerVisuals : byte
{
    Online
}
