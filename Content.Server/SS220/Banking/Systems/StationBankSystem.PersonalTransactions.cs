// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text;
using Content.Server.SS220.Banking.Components;
using Content.Server.SS220.Economy.CashStacks;
using Content.Server.Stack;
using Content.Shared.Cargo.Components;
using Content.Shared.Access;
using Content.Shared.SS220.Banking;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private static readonly ProtoId<StackPrototype> RealCredits = "Credit";
    private const int PrintSheetCharacters = 18000;
    private const int MaxSheetsPerPrint = 8;
    [Dependency] private StackSystem _bankStacks = default!;
    [Dependency] private CashStackSystem _cashStacks = default!;

    private string Deposit(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor, BankAccount account, EntityUid used)
    {
        if (_hands.GetActiveItem(actor) != used || !IsBankEntityAvailable(used))
            return "bank-cash-required";

        if (!_actionBlocker.CanUseHeldEntity(actor, used))
            return "bank-cash-required";

        if (HasComp<BankCertificateComponent>(used))
            return RedeemCertificate(ledger, terminal, actor, account.Id, GetNetEntity(used));

        if (!HasComp<CashComponent>(used) || !TryComp<StackComponent>(used, out var stack))
            return "bank-cash-invalid";

        if (stack.Unlimited || stack.StackTypeId != RealCredits)
            return "bank-cash-invalid";

        if (stack.Count <= 0 || stack.Count > _bankStacks.GetMaxCount(stack))
            return "bank-cash-invalid";

        var amount = stack.Count;
        if (amount > MaxBalance - account.Balance)
            return "bank-balance-limit";

        // The entire physical stack must be consumed by the native stack system before crediting it.
        if (!_bankStacks.TryUse((used, stack), amount))
            return "bank-cash-invalid";

        account.Balance += amount;
        Audit(ledger, terminal, actor, BankOperation.Deposit, target: account, amount: amount, reference: Loc.GetString("bank-paper-cash"));
        return "bank-operation-success";
    }

    private string Withdraw(Entity<StationBankLedgerComponent> ledger, EntityUid terminal, EntityUid actor, BankAccount account, int amount)
    {
        if (amount <= 0 || amount > MaxBalance)
            return "bank-invalid-amount";
        if (amount > account.Balance)
            return "bank-insufficient-funds";

        // Reserve funds before dispensing; the shared payout service cleans up a failed partial issue.
        account.Balance -= amount;
        if (!_cashStacks.TryPay(amount, Transform(terminal).Coordinates))
        {
            account.Balance += amount;
            return "bank-invalid-operation";
        }

        Audit(ledger, terminal, actor, BankOperation.Withdraw, source: account, amount: amount);
        return "bank-operation-success";
    }

    private bool InvoiceActive(PersonalBankTerminalComponent terminal, EntityUid station)
    {
        if (terminal.InvoiceAmount <= 0 || terminal.InvoiceStation != station)
            return false;

        return _timing.CurTime < terminal.InvoiceExpiry;
    }

    private string SetInvoice(Entity<StationBankLedgerComponent> ledger, Entity<PersonalBankTerminalComponent> terminal,
        PersonalBankSessionComponent session, BankAccount creator, string destination, int amount)
    {
        if (amount <= 0 || amount > MaxBalance)
            return "bank-invalid-amount";

        if (InvoiceActive(terminal.Comp, ledger.Owner))
            return "bank-invoice-busy";

        if (string.IsNullOrEmpty(destination))
            destination = creator.Id;
        if (!ledger.Comp.Accounts.TryGetValue(destination, out var recipient) || recipient.Frozen)
            return "bank-account-missing";

        if (recipient != creator)
        {
            if (recipient.Kind == BankAccountKind.Personal || session.Card is not { } card)
                return "bank-invoice-destination-denied";

            if (!CanInvoiceDepartment(card, recipient.Id))
                return "bank-invoice-destination-denied";
        }

        terminal.Comp.InvoiceTarget = recipient.Id;
        terminal.Comp.InvoiceCreator = creator.Id;
        terminal.Comp.InvoiceStation = ledger.Owner;
        terminal.Comp.InvoiceAmount = amount;
        terminal.Comp.InvoiceExpiry = _timing.CurTime + TimeSpan.FromMinutes(5);
        terminal.Comp.InvoiceSerial++;
        return "bank-invoice-created";
    }

    private bool CanInvoiceDepartment(EntityUid card, string accountId)
    {
        var access = _access.FindAccessTags(card);
        if (access.Contains(CaptainAccess))
            return true;

        ProtoId<AccessLevelPrototype>? required = accountId switch
        {
            "STATION" or "COMMAND" or "CIVILIAN" => PersonnelAccess,
            "ENGINEERING" => "ChiefEngineer",
            "MEDICAL" => "ChiefMedicalOfficer",
            "SCIENCE" => "ResearchDirector",
            "SECURITY" => "HeadOfSecurity",
            "CARGO" => "Quartermaster",
            _ => null
        };
        return required is { } level && access.Contains(level);
    }

    private static string ClearInvoice(PersonalBankTerminalComponent terminal)
    {
        terminal.InvoiceTarget = "";
        terminal.InvoiceCreator = "";
        terminal.InvoiceStation = null;
        terminal.InvoiceAmount = 0;
        terminal.InvoiceExpiry = TimeSpan.Zero;
        terminal.InvoiceSerial++;
        return "bank-invoice-cleared";
    }

    private string PayInvoice(Entity<StationBankLedgerComponent> ledger, Entity<PersonalBankTerminalComponent> terminal,
        EntityUid actor, BankAccount payer)
    {
        if (!InvoiceActive(terminal.Comp, ledger.Owner))
            return "bank-invoice-missing";

        var destination = terminal.Comp.InvoiceTarget;
        if (payer.Id == destination)
            return "bank-same-account";

        // The card and exact invoice have been validated by the tap or confirmation handler.
        if (!_bankPowerCell.TryUseCharge(terminal.Owner, PaymentCharge))
            return "power-cell-insufficient";

        var amount = terminal.Comp.InvoiceAmount;
        var result = Transfer(ledger, terminal, actor, payer.Id, destination, amount, BankOperation.Payment);
        if (result != "bank-operation-success")
            return result;

        // The invoice is consumed before printing; a receipt cannot authorize a second payment.
        ClearInvoice(terminal.Comp);
        var recipient = ledger.Comp.Accounts[destination];
        var entry = ledger.Comp.Audit[^1];
        var receipt = Loc.GetString("bank-payment-receipt",
            ("station", Escape(MetaData(ledger).EntityName)), ("number", entry.Number),
            ("time", entry.Time.ToString(@"hh\:mm\:ss")), ("payer", Escape(payer.Id)),
            ("recipient", Escape(recipient.Name)), ("account", Escape(recipient.Id)), ("amount", amount));
        PrintPaper(ReceiptPrototype, terminal, receipt, ReceiptPrintSound);
        _bankAudio.PlayPvs(PaymentSuccessSound, terminal);
        return result;
    }

    private string PrintPersonalHistory(Entity<StationBankLedgerComponent> ledger, Entity<PersonalBankTerminalComponent> terminal,
        PersonalBankSessionComponent session, BankAccount account)
    {
        if (_timing.CurTime < terminal.Comp.NextPrint)
            return "bank-operation-wait";

        terminal.Comp.NextPrint = _timing.CurTime + TimeSpan.FromSeconds(5);
        if (session.PrintOffset >= session.PrintTotal)
        {
            session.PrintOffset = 0;
            session.PrintTotal = account.History.Count;
        }

        // Emit a complete statement, segmented into physical sheets only when the log exceeds the paper's size.
        // A very large statement can be continued by the same session without spawning unlimited papers at once.
        for (var sheet = 0; sheet < MaxSheetsPerPrint; sheet++)
        {
            var text = new StringBuilder();
            text.AppendLine(Loc.GetString("bank-personal-paper-heading", ("station", Escape(MetaData(ledger).EntityName)),
                ("name", Escape(account.Name)), ("id", account.Id), ("balance", account.Balance)));
            text.AppendLine();
            text.AppendLine(Loc.GetString("bank-paper-operations"));
            while (session.PrintOffset < session.PrintTotal)
            {
                var entry = ledger.Comp.Audit[account.History[session.PrintOffset]];
                var line = FormatPaperEntry(entry);
                if (text.Length + line.Length + 4 > PrintSheetCharacters)
                    break;

                text.AppendLine(line);
                text.AppendLine();
                session.PrintOffset++;
            }

            text.AppendLine(Loc.GetString("bank-personal-paper-progress", ("printed", session.PrintOffset), ("total", session.PrintTotal)));
            PrintPaper(ReportPrototype, terminal, text.ToString(), sheet == 0 ? ReportPrintSound : null);
            if (session.PrintOffset >= session.PrintTotal)
                break;
        }

        Audit(ledger, terminal, session.Actor, BankOperation.Print);
        return session.PrintOffset < session.PrintTotal ? "bank-print-more" : "bank-report-printed";
    }
}
