// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Stylesheets.Palette;
using Content.Shared.SS220.Photocopier;

namespace Content.Client.SS220.Forensics;

/// <summary>
/// Colors for the analyzer's sample codes and copier indicator.
/// </summary>
public static class MicroFiberAnalyzerColors
{
    public static readonly Color CodeText = Color.LightGray;

    /// <summary>
    /// Shows the state of the linked copier independently of the selected report.
    /// </summary>
    public static Color GetPrinterColor(PhotocopierReportStatus status)
    {
        return status switch
        {
            PhotocopierReportStatus.Ready => Palettes.Status.Good,
            PhotocopierReportStatus.Busy => Palettes.Status.Warning,
            PhotocopierReportStatus.NoPower or PhotocopierReportStatus.OutOfToner => Palettes.Status.Critical,
            _ => Color.LightGray,
        };
    }
}
