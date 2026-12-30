// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Forensics;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Forensics;

/// <summary>
/// Displays private analysis progress and stored samples from the analyzer.
/// </summary>
public sealed class MicroFiberAnalyzerBoundUserInterface : BoundUserInterface
{
    private MicroFiberAnalyzerMenu? _window;
    private bool _awaitingSnapshot;

    public MicroFiberAnalyzerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<MicroFiberAnalyzerMenu>();
        _window.Eject.OnPressed += _ => SendMessage(new MicroFiberAnalyzerEjectMessage(_window.PendingCapsule));
        _window.PrinterButton.OnPressed += _ => Print();
        _window.Analyze.OnPressed += _ => Analyze();
        _window.ClearCapsule.OnPressed += _ =>
            SendMessage(new MicroFiberAnalyzerEjectMessage(_window.PendingCapsule, clear: true));
        _window.SaveDescription.OnPressed += _ => SaveDescription();
        // Keep the request after the interaction that opens the UI in the same prediction tick.
        _awaitingSnapshot = true;
        SendPredictedMessage(new MicroFiberAnalyzerRequestResultsMessage());
    }

    private void Analyze()
    {
        if (_window == null)
            return;

        if (_window.Analyze.Disabled)
            return;

        if (_window.SelectedSampleId != null)
            return;

        SendMessage(new MicroFiberAnalyzerAnalyzeMessage(_window.PendingCapsule));
    }

    private void SaveDescription()
    {
        if (_window == null)
            return;

        if (_window.SaveDescription.Disabled)
            return;

        if (_window.SelectedSampleId == null)
            return;

        SendMessage(new MicroFiberAnalyzerSetDescriptionMessage(
            _window.SelectedSampleId.Value, _window.DescriptionRevision, _window.DescriptionEdit.Text));
    }

    private void Print()
    {
        if (_window == null)
            return;

        if (_window.PrinterButton.Disabled)
            return;

        if (_window.IsComparing)
        {
            PrintComparison(_window);
            return;
        }

        if (_window.SelectedSampleId == null)
            return;

        _window.StartPrintCooldown();
        var sample = new MicroFiberSampleRevision(_window.SelectedSampleId.Value, _window.DescriptionRevision);
        SendMessage(new MicroFiberAnalyzerPrintMessage(sample));
    }

    private void PrintComparison(MicroFiberAnalyzerMenu window)
    {
        if (window.ComparisonFirst == null || window.ComparisonSecond == null)
            return;

        window.StartPrintCooldown();
        SendMessage(new MicroFiberAnalyzerPrintComparisonMessage(
            window.ComparisonFirst.Value, window.ComparisonSecond.Value));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (_window == null)
            return;

        switch (message)
        {
            case MicroFiberAnalyzerResultsMessage results:
                if (_awaitingSnapshot && results.History == null)
                    break;

                _awaitingSnapshot = !_window.TryUpdateResults(results);
                if (_awaitingSnapshot)
                    SendMessage(new MicroFiberAnalyzerRequestResultsMessage());

                break;
            case MicroFiberAnalyzerPrinterMessage printer:
                _window.UpdatePrinter(printer.Status, printer.PrintReadyAt);
                break;
        }
    }
}
