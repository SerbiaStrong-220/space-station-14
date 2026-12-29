// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Paper;
using Content.Shared.SS220.Banking;
using Robust.Shared.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private static readonly EntProtoId ReportPrototype = "PaperBankAuditReport";

    private static readonly EntProtoId ReceiptPrototype = "PaperBankReceipt";
    private static readonly SoundSpecifier ReportPrintSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");
    private static readonly SoundSpecifier ReceiptPrintSound = new SoundPathSpecifier("/Audio/Machines/short_print_and_rip.ogg");

    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedAudioSystem _bankAudio = default!;

    private string PrintAudit(Entity<StationBankLedgerComponent> ledger, Entity<BankConsoleComponent> terminal, EntityUid actor,
        BankConsoleSession session)
    {
        if (session.Page != BankPage.Audit)
            return "bank-invalid-operation";

        if (_timing.CurTime < terminal.Comp.NextPrint)
            return "bank-operation-wait";

        terminal.Comp.NextPrint = _timing.CurTime + TimeSpan.FromSeconds(3);
        var text = new StringBuilder();
        text.AppendLine(Loc.GetString("bank-paper-heading", ("station", Escape(MetaData(ledger).EntityName))));

        var total = ledger.Comp.Audit.Count;
        var last = Math.Min((long) session.Offset + PageSize, total);
        text.AppendLine(Loc.GetString("bank-paper-range", ("start", Math.Min((long) session.Offset + 1, total)),
            ("end", last), ("total", total)));

        text.AppendLine();
        text.AppendLine(Loc.GetString("bank-paper-balances"));
        var kinds = Enum.GetValues<BankAccountKind>();
        var summaries = new (long Balance, int Count, int Frozen)[kinds.Length];

        foreach (var account in ledger.Comp.Accounts.Values)
        {
            ref var summary = ref summaries[(int) account.Kind];
            summary.Balance += GetAccountBalance(ledger, account);
            summary.Count++;
            if (account.Frozen)
                summary.Frozen++;
        }

        foreach (var kind in kinds)
        {
            var summary = summaries[(int) kind];
            text.AppendLine(Loc.GetString("bank-paper-summary", ("kind", Loc.GetString($"bank-kind-{kind.ToString().ToLowerInvariant()}")),
                ("count", summary.Count), ("balance", summary.Balance), ("frozen", summary.Frozen)));
        }

        var relevantAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = session.Offset; i < last; i++)
        {
            var entry = ledger.Comp.Audit[i];
            relevantAccounts.Add(entry.Source);
            relevantAccounts.Add(entry.Target);
        }

        text.AppendLine();
        text.AppendLine(Loc.GetString("bank-paper-accounts"));
        foreach (var account in ledger.Comp.Accounts.Values)
        {
            if (account.Kind == BankAccountKind.Personal && !relevantAccounts.Contains(account.Id))
                continue;

            text.AppendLine(Loc.GetString("bank-paper-account", ("id", account.Id), ("name", Escape(account.Name)),
                ("balance", GetAccountBalance(ledger, account)), ("state", Loc.GetString(account.Frozen ? "bank-frozen" : "bank-active"))));
        }

        text.AppendLine();
        text.AppendLine(Loc.GetString("bank-paper-operations"));

        for (var i = session.Offset; i < last; i++)
        {
            var entry = ledger.Comp.Audit[i];
            text.AppendLine(FormatPaperEntry(entry));
            text.AppendLine();
        }

        PrintPaper(ReportPrototype, terminal, text.ToString(), ReportPrintSound);
        Audit(ledger, terminal, actor, BankOperation.Print);

        return "bank-report-printed";
    }

    private void PrintPaper(EntProtoId prototype, EntityUid terminal, string content, SoundSpecifier? sound)
    {
        var paper = SpawnNextToOrDrop(prototype, terminal);
        _paper.SetContent(paper, content);
        if (sound != null)
            _bankAudio.PlayPvs(sound, terminal);
    }

    private string FormatPaperEntry(BankAuditView entry)
    {
        return Loc.GetString("bank-paper-entry",
            ("number", entry.Number), ("time", entry.Time.ToString(@"hh\:mm\:ss")),
            ("operation", Loc.GetString($"bank-operation-{entry.Operation.ToString().ToLowerInvariant()}")),
            ("actor", Escape(entry.Actor)), ("terminal", Escape(entry.Terminal)),
            ("source", DisplayReference(entry.Source)), ("target", DisplayReference(entry.Target)), ("amount", entry.Amount));
    }

    private static string DisplayReference(string value)
    {
        return value.Length == 0 ? "-" : Escape(value);
    }

    private static string Escape(string value)
    {
        return FormattedMessage.EscapeText(value.Length <= 96 ? value : value[..96]);
    }
}
