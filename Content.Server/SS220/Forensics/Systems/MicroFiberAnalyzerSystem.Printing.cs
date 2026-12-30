// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text;
using Content.Server.SS220.Forensics.Components;
using Content.Server.SS220.Photocopier;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.SS220.Forensics;
using Content.Shared.SS220.Photocopier;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Forensics.Systems;

public sealed partial class MicroFiberAnalyzerSystem
{
    private void InitializePrinting()
    {
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, LinkAttemptEvent>(OnLinkAttempt);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, NewLinkEvent>(OnNewLink);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, PortDisconnectedEvent>(OnPortDisconnected);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, PhotocopierStatusChangedEvent>(OnPhotocopierStatusChanged);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerPrintMessage>(OnPrint);
        SubscribeLocalEvent<MicroFiberAnalyzerComponent, MicroFiberAnalyzerPrintComparisonMessage>(
            OnPrintComparison);
    }

    private void OnLinkAttempt(Entity<MicroFiberAnalyzerComponent> ent, ref LinkAttemptEvent args)
    {
        if (args.Source != ent.Owner || args.SourcePort != MicroFiberAnalyzerUi.ReportSourcePort.Id)
            return;

        if (args.SinkPort != MicroFiberAnalyzerUi.ReportSinkPort.Id)
        {
            args.Cancel();
            return;
        }

        if (!HasComp<PhotocopierComponent>(args.Sink))
            args.Cancel();
    }

    private void OnNewLink(Entity<MicroFiberAnalyzerComponent> ent, ref NewLinkEvent args)
    {
        if (args.Source != ent.Owner || args.SourcePort != MicroFiberAnalyzerUi.ReportSourcePort.Id)
            return;

        if (args.SinkPort != MicroFiberAnalyzerUi.ReportSinkPort.Id)
            return;

        if (!HasComp<PhotocopierComponent>(args.Sink))
            return;

        foreach (var previous in _deviceLink.GetLinkedSinks((ent.Owner, null),
            MicroFiberAnalyzerUi.ReportSourcePort))
        {
            if (previous == args.Sink)
                continue;

            _deviceLink.RemoveSinkFromSource(ent, previous);
        }

        ent.Comp.LinkedPhotocopier = args.Sink;
        SendPrinterStatus(ent, GetPrinterStatus(ent));
    }

    private void OnPortDisconnected(Entity<MicroFiberAnalyzerComponent> ent, ref PortDisconnectedEvent args)
    {
        if (args.Port != MicroFiberAnalyzerUi.ReportSourcePort.Id)
            return;

        // The link system raises this event before removing the old link from its tables.
        ent.Comp.LinkedPhotocopier = null;
        SendPrinterStatus(ent, GetPrinterStatus(ent));
    }

    private void OnPhotocopierStatusChanged(Entity<MicroFiberAnalyzerComponent> ent,
        ref PhotocopierStatusChangedEvent args)
    {
        if (args.Copier == ent.Comp.LinkedPhotocopier)
            UpdatePrinterStatus(ent);
    }

    private void UpdatePrinterStatus(Entity<MicroFiberAnalyzerComponent> ent)
    {
        var status = GetPrinterStatus(ent);
        if (ent.Comp.PrinterStatus != status)
            SendPrinterStatus(ent, status);
    }

    private void SendPrinterStatus(Entity<MicroFiberAnalyzerComponent> ent, PhotocopierReportStatus status)
    {
        ent.Comp.PrinterStatus = status;
        MicroFiberAnalyzerPrinterMessage? message = null;
        foreach (var actor in _ui.GetActors(ent.Owner, MicroFiberAnalyzerUiKey.Key))
        {
            if (!CanAccess(ent, actor))
                continue;

            message ??= new MicroFiberAnalyzerPrinterMessage(status, ent.Comp.PrintReadyAt);
            _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, message, actor);
        }
    }

    private EntityUid? FindLinkedPhotocopier(Entity<MicroFiberAnalyzerComponent> ent)
    {
        if (!TryComp<DeviceLinkSourceComponent>(ent.Owner, out var source))
            return null;

        foreach (var printer in _deviceLink.GetLinkedSinks((ent.Owner, source),
            MicroFiberAnalyzerUi.ReportSourcePort))
        {
            if (!IsLinkedPhotocopier(ent, printer))
                continue;

            return printer;
        }

        return null;
    }

    private bool IsLinkedPhotocopier(Entity<MicroFiberAnalyzerComponent> ent, EntityUid printer)
    {
        if (TerminatingOrDeleted(printer))
            return false;

        if (!HasComp<PhotocopierComponent>(printer))
            return false;

        if (!HasComp<DeviceLinkSinkComponent>(printer))
            return false;

        return _deviceLink.GetLinks(ent, printer).Contains(
            (MicroFiberAnalyzerUi.ReportSourcePort, MicroFiberAnalyzerUi.ReportSinkPort));
    }

    private PhotocopierReportStatus GetPrinterStatus(Entity<MicroFiberAnalyzerComponent> ent)
    {
        if (ent.Comp.LinkedPhotocopier == null)
            return PhotocopierReportStatus.Disconnected;

        var printer = ent.Comp.LinkedPhotocopier.Value;
        if (!IsLinkedPhotocopier(ent, printer))
            return PhotocopierReportStatus.Disconnected;

        return _photocopier.GetReportStatus(printer);
    }

    private void OnPrint(Entity<MicroFiberAnalyzerComponent> ent, ref MicroFiberAnalyzerPrintMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (!TryGetPrintSample(ent, args.Actor, args.Sample, out var sample))
            return;

        if (!TryGetReportPrinter(ent, args.Actor, out var printer))
            return;

        QueueReport(ent, printer, ent.Comp.MachineOutput,
            Loc.GetString("micro-fiber-analyzer-report-title"), CreateReport(sample));
    }

    private void OnPrintComparison(
        Entity<MicroFiberAnalyzerComponent> ent,
        ref MicroFiberAnalyzerPrintComparisonMessage args)
    {
        if (!CanAccess(ent, args.Actor))
            return;

        if (args.First.SampleId == args.Second.SampleId)
            return;

        if (!TryGetPrintSample(ent, args.Actor, args.First, out var first))
            return;

        if (!TryGetPrintSample(ent, args.Actor, args.Second, out var second))
            return;

        if (!TryGetReportPrinter(ent, args.Actor, out var printer))
            return;

        QueueReport(ent, printer, ent.Comp.ComparisonOutput,
            Loc.GetString("micro-fiber-analyzer-comparison-report-title"), CreateComparisonReport(first, second));
    }

    private bool TryGetReportPrinter(
        Entity<MicroFiberAnalyzerComponent> ent,
        EntityUid actor,
        out EntityUid printer)
    {
        printer = default;
        if (_timing.CurTime < ent.Comp.PrintReadyAt)
        {
            NotifyPrinterUnavailable(ent, actor);
            return false;
        }

        if (GetPrinterStatus(ent) != PhotocopierReportStatus.Ready)
        {
            NotifyPrinterUnavailable(ent, actor);
            return false;
        }

        if (ent.Comp.LinkedPhotocopier == null)
            return false;

        printer = ent.Comp.LinkedPhotocopier.Value;
        return true;
    }

    private void QueueReport(
        Entity<MicroFiberAnalyzerComponent> ent,
        EntityUid printer,
        EntProtoId prototype,
        string title,
        string content)
    {
        if (!_photocopier.TryQueueReport(printer, prototype, title, content))
        {
            SendPrinterStatus(ent, GetPrinterStatus(ent));
            return;
        }

        ent.Comp.PrintReadyAt = _timing.CurTime + ent.Comp.PrintCooldown;
        SendPrinterStatus(ent, GetPrinterStatus(ent));
    }

    private string CreateComparisonReport(
        MicroFiberAnalyzerHistoryEntry first,
        MicroFiberAnalyzerHistoryEntry second)
    {
        var text = new StringBuilder();
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-comparison-report-header"));
        text.AppendLine();
        AppendComparisonSample(text, first, 1);
        AppendComparisonSample(text, second, 2);
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-comparison-report-matches"));
        var gloveMatches = MicroFiberComparison.FindGloveMatches(first.GloveMicroFibers, second.GloveMicroFibers);
        var storageMatches = MicroFiberComparison.FindStorageMatches(first.StorageMicroFibers, second.StorageMicroFibers);
        AppendGloveResults(text, gloveMatches,
            emptyKey: "micro-fiber-analyzer-interface-compare-no-profiles");
        AppendStorageResults(text, storageMatches,
            emptyKey: "micro-fiber-analyzer-interface-compare-no-storage-micro-fibers");
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-interface-compare-note"));
        text.AppendLine();
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-footer"));
        return text.ToString();
    }

    private void AppendComparisonSample(
        StringBuilder text,
        MicroFiberAnalyzerHistoryEntry sample,
        int number)
    {
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-comparison-report-sample",
            ("number", number), ("identifier", FormattedMessage.EscapeText(sample.Identifier))));
        if (!string.IsNullOrEmpty(sample.SourceName))
            text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-source",
                ("source", FormattedMessage.EscapeText(sample.SourceName))));

        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-analyzed-at",
            ("time", MicroFiberAnalyzerUi.FormatRoundTime(sample.AnalyzedAt))));
        AppendReportDescription(text, sample.Description);
        text.AppendLine();
    }

    private void NotifyPrinterUnavailable(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor)
    {
        _popup.PopupEntity(Loc.GetString("forensic-scanner-printer-not-ready"), ent, actor);
        SendPrinterStatus(ent, GetPrinterStatus(ent));
    }

    /// <summary>
    /// Formats the official security report, escaping sample values while preserving the template's markup.
    /// </summary>
    private string CreateReport(MicroFiberAnalyzerHistoryEntry sample)
    {
        var text = new StringBuilder();
        AppendReportHeader(text, sample);
        AppendGloveResults(text, sample.GloveMicroFibers, "micro-fiber-analyzer-interface-no-traces");
        AppendStorageResults(text, sample.StorageMicroFibers);
        AppendReportDescription(text, sample.Description);
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-footer"));
        return text.ToString();
    }

    private void AppendReportHeader(StringBuilder text, MicroFiberAnalyzerHistoryEntry sample)
    {
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-header",
            ("identifier", FormattedMessage.EscapeText(sample.Identifier))));
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-analyzed-at",
            ("time", MicroFiberAnalyzerUi.FormatRoundTime(sample.AnalyzedAt))));
        if (!string.IsNullOrEmpty(sample.SourceName))
            text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-source",
                ("source", FormattedMessage.EscapeText(sample.SourceName))));

        text.AppendLine();
    }

    private void AppendGloveResults(
        StringBuilder text,
        List<GloveMicroFiberTrace> traces,
        LocId emptyKey)
    {
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-results",
            ("count", traces.Count)));
        text.AppendLine();

        if (traces.Count == 0)
        {
            text.AppendLine(Loc.GetString(emptyKey));
            text.AppendLine();
        }

        for (var i = 0; i < traces.Count; i++)
        {
            var trace = traces[i];
            var name = _prototype.TryIndex(trace.Prototype, out var prototype)
                ? prototype.Name
                : Loc.GetString("micro-fiber-analyzer-interface-unknown-type");
            text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-trace",
                ("number", i + 1), ("type", FormattedMessage.EscapeText(name)),
                ("code", FormattedMessage.EscapeText(trace.Code))));
            text.AppendLine();
        }
    }

    private void AppendStorageResults(
        StringBuilder text,
        List<StorageMicroFiberTrace> traces,
        LocId? emptyKey = null)
    {
        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-storage-micro-fibers",
            ("count", traces.Count)));
        if (traces.Count == 0 && emptyKey != null)
            text.AppendLine(Loc.GetString(emptyKey.Value));

        for (var i = 0; i < traces.Count; i++)
        {
            var trace = traces[i];
            text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-storage-micro-fiber",
                ("number", i + 1), ("type", FormattedMessage.EscapeText(GetStorageMicroFiberName(trace))),
                ("code", FormattedMessage.EscapeText(trace.Code))));
            text.AppendLine();
        }
        text.AppendLine();
    }

    private void AppendReportDescription(StringBuilder text, string description)
    {
        if (string.IsNullOrEmpty(description))
            return;

        text.AppendLine(Loc.GetString("micro-fiber-analyzer-report-description",
            ("description", FormattedMessage.EscapeText(description))));
        text.AppendLine();
    }

    private string GetStorageMicroFiberName(StorageMicroFiberTrace trace)
    {
        if (!string.IsNullOrEmpty(trace.SourceName))
            return trace.SourceName;

        if (_prototype.TryIndex(trace.Prototype, out var prototype))
            return prototype.Name;

        return Loc.GetString("micro-fiber-analyzer-interface-unknown-item");
    }

    private bool TryGetPrintSample(Entity<MicroFiberAnalyzerComponent> ent, EntityUid actor,
        MicroFiberSampleRevision requested, out MicroFiberAnalyzerHistoryEntry sample)
    {
        sample = null!;
        if (requested.SampleId <= 0 || requested.SampleId > ent.Comp.History.Count)
            return false;

        sample = ent.Comp.History[requested.SampleId - 1];
        if (sample.DescriptionRevision == requested.DescriptionRevision)
            return true;

        _popup.PopupEntity(Loc.GetString("micro-fiber-analyzer-print-description-changed"), ent, actor);
        _ui.ServerSendUiMessage(ent.Owner, MicroFiberAnalyzerUiKey.Key, GetResults(ent), actor);
        return false;
    }
}
