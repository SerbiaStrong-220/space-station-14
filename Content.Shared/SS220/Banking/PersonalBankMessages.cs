// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Banking;

[Serializable, NetSerializable]
public enum PersonalBankUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum PersonalBankMode : byte
{
    Atm,
    Pda,
    Payment
}

[Serializable, NetSerializable]
public enum PersonalBankAction : byte
{
    Refresh,
    Login,
    ReplaceCard,
    Eject,
    Logout,
    Transfer,
    Withdraw,
    History,
    Print,
    SetInvoice,
    ClearInvoice,
    Pay,
    ClaimAccount
}

[Serializable, NetSerializable]
public sealed class OpenPersonalBankMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class PersonalBankRequest(int token, PersonalBankAction action, string pin = "", string target = "",
    int amount = 0, int offset = 0) : BoundUserInterfaceMessage
{
    public readonly int Token = token;
    public readonly PersonalBankAction Action = action;
    public readonly string Pin = pin;
    public readonly string Target = target;
    public readonly int Amount = amount;
    public readonly int Offset = offset;
}

[Serializable, NetSerializable]
public sealed class PersonalBankView(PersonalBankMode mode, bool online, int token, bool cardInserted, bool cardRecognized, bool replacementAllowed, bool manualClaimAllowed,
    BankAccountView? account, BankAuditView[] history, int offset, int historyCount, string invoiceId, string invoiceName,
    int invoiceAmount, bool canCancelInvoice, bool paymentConfirmation, bool printMore, string status) : BoundUserInterfaceMessage
{
    public readonly PersonalBankMode Mode = mode;
    public readonly bool Online = online;
    public readonly int Token = token;
    public readonly bool CardInserted = cardInserted;
    public readonly bool CardRecognized = cardRecognized;
    public readonly bool ReplacementAllowed = replacementAllowed;
    public readonly bool ManualClaimAllowed = manualClaimAllowed;
    public readonly BankAccountView? Account = account;
    public readonly BankAuditView[] History = history;
    public readonly int Offset = offset;
    public readonly int HistoryCount = historyCount;
    public readonly string InvoiceId = invoiceId;
    public readonly string InvoiceName = invoiceName;
    public readonly int InvoiceAmount = invoiceAmount;
    public readonly bool CanCancelInvoice = canCancelInvoice;
    public readonly bool PaymentConfirmation = paymentConfirmation;
    public readonly bool PrintMore = printMore;
    public readonly string Status = status;
}
