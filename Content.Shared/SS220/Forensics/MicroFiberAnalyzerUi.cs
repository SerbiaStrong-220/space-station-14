// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using Content.Shared.DeviceLinking;
using Content.Shared.SS220.Photocopier;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// Shared analyzer limits and formatting for sample descriptions and history.
/// </summary>
public static class MicroFiberAnalyzerUi
{
    /// <summary>
    /// The analyzer port used to establish a report printer link.
    /// </summary>
    public static readonly ProtoId<SourcePortPrototype> ReportSourcePort = "MicroFiberReport";

    /// <summary>
    /// The copier port accepting report printer links.
    /// </summary>
    public static readonly ProtoId<SinkPortPrototype> ReportSinkPort = "PrintDocument";

    /// <summary>
    /// Number of random bytes in a glove or storage material code.
    /// </summary>
    public const int SourceCodeByteCount = 16;

    /// <summary>
    /// Each byte of the material code is represented by two hexadecimal digits.
    /// </summary>
    public const int SourceCodeLength = SourceCodeByteCount * 2;

    /// <summary>
    /// Maximum description length accepted by the editor and server.
    /// </summary>
    public const int MaxDescriptionLength = 512;

    /// <summary>
    /// Formats an archive sample's name from its permanent identifier.
    /// </summary>
    public static string GetSampleName(MicroFiberAnalyzerHistoryEntry sample)
    {
        return Loc.GetString("micro-fiber-analyzer-interface-history-sample", ("identifier", sample.Identifier));
    }

    /// <summary>
    /// Displays how and when a sample was collected, independently of its analysis.
    /// </summary>
    public static string FormatCollection(MicroFiberScannerMode mode, TimeSpan collectedAt)
    {
        return Loc.GetString("micro-fiber-sample-collection",
            ("mode", SharedMicroFiberScannerSystem.GetModeName(mode)), ("time", FormatRoundTime(collectedAt)));
    }

    /// <summary>
    /// Formats a recorded round duration as hours, minutes and seconds without wrapping after a day.
    /// </summary>
    public static string FormatRoundTime(TimeSpan roundTime)
    {
        if (roundTime < TimeSpan.Zero)
            roundTime = TimeSpan.Zero;

        var hours = roundTime.Ticks / TimeSpan.TicksPerHour;
        return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}:{2:D2}",
            hours, roundTime.Minutes, roundTime.Seconds);
    }
}

/// <summary>
/// The interface used to examine a capsule inserted into the microfiber analyzer.
/// </summary>
[Serializable, NetSerializable]
public enum MicroFiberAnalyzerUiKey : byte
{
    Key,
}

/// <summary>
/// A stored snapshot of a physical sample previously inserted into this analyzer.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerHistoryEntry
{
    /// <summary>
    /// The sample's permanent number within this analyzer.
    /// </summary>
    public readonly int Id;

    /// <summary>
    /// The glove identities and types captured when analysis completed.
    /// </summary>
    public readonly List<GloveMicroFiberTrace> GloveMicroFibers;

    /// <summary>
    /// The individual material profiles captured when analysis completed.
    /// </summary>
    public readonly List<StorageMicroFiberTrace> StorageMicroFibers;

    /// <summary>
    /// The investigator's description of this analysis record.
    /// </summary>
    public readonly string Description;

    /// <summary>
    /// Incremented on each edit to prevent overwriting another operator's changes.
    /// </summary>
    public readonly uint DescriptionRevision;

    /// <summary>
    /// Identifies the version of this record used to prepare a report.
    /// </summary>
    public MicroFiberSampleRevision Revision => new(Id, DescriptionRevision);

    /// <summary>
    /// The round, analyzer UID and local history number identifying this completed analysis.
    /// </summary>
    public readonly string Identifier;

    /// <summary>
    /// The scanned item's name captured on the physical sample.
    /// </summary>
    public readonly string SourceName;

    /// <summary>
    /// Scanner setting at the time of collection.
    /// </summary>
    public readonly MicroFiberScannerMode Mode;

    /// <summary>
    /// Elapsed round time at collection, before the capsule was analyzed.
    /// </summary>
    public readonly TimeSpan CollectedAt;

    /// <summary>
    /// Elapsed round time when this sample's analysis completed, retained as a permanent snapshot.
    /// </summary>
    public readonly TimeSpan AnalyzedAt;

    public MicroFiberAnalyzerHistoryEntry(int id, List<GloveMicroFiberTrace> gloveMicroFibers,
        MicroFiberScannerMode mode, TimeSpan collectedAt,
        string description = "", string identifier = "", string sourceName = "",
        List<StorageMicroFiberTrace>? storageMicroFibers = null, TimeSpan analyzedAt = default,
        uint descriptionRevision = 0)
    {
        Id = id;
        GloveMicroFibers = gloveMicroFibers;
        StorageMicroFibers = storageMicroFibers ?? [];
        Description = description;
        Identifier = identifier;
        SourceName = sourceName;
        Mode = mode;
        CollectedAt = collectedAt;
        AnalyzedAt = analyzedAt;
        DescriptionRevision = descriptionRevision;
    }

    /// <summary>
    /// Replaces the description without changing the evidence or previously sent history snapshots.
    /// </summary>
    public MicroFiberAnalyzerHistoryEntry WithDescription(string description)
    {
        return new MicroFiberAnalyzerHistoryEntry(Id, GloveMicroFibers, Mode, CollectedAt,
            description: description,
            identifier: Identifier,
            sourceName: SourceName,
            storageMicroFibers: StorageMicroFibers,
            analyzedAt: AnalyzedAt,
            descriptionRevision: DescriptionRevision + 1);
    }
}

/// <summary>
/// A single accepted edit. Only the operator who saved it receives OwnEdit.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct MicroFiberDescriptionUpdate(int SampleId, string Description, bool OwnEdit = false);

/// <summary>
/// Identifies one insertion, so a delayed request cannot erase a new sample on a reused capsule.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct MicroFiberCapsuleId(NetEntity Entity, uint Insertion);

/// <summary>
/// Public display state of the analyzer. Sample contents stay in the private interface.
/// </summary>
[Serializable, NetSerializable]
public enum MicroFiberAnalyzerVisuals : byte
{
    State,
}

/// <summary>
/// Controls the screen and capsule layers without exposing any sample data.
/// </summary>
[Serializable, NetSerializable]
public enum MicroFiberAnalyzerState : byte
{
    Idle,
    EmptyCapsule,
    Loaded,
    Analyzing,
}

/// <summary>
/// Private completed analyses and the pending sample's status, sent only to users of the interface.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerResultsMessage : BoundUserInterfaceMessage
{
    /// <summary>
    /// The server-side analyzer UID used in completed sample identifiers.
    /// </summary>
    public required int AnalyzerId { get; init; }

    /// <summary>
    /// Whether the inserted capsule contains a collected sample, including a sample without traces.
    /// </summary>
    public required bool Used { get; init; }

    /// <summary>
    /// Whether a capsule is physically inserted and can be ejected.
    /// </summary>
    public required bool HasCapsule { get; init; }

    /// <summary>
    /// When the printer can produce another report.
    /// </summary>
    public required TimeSpan PrintReadyAt { get; init; }

    /// <summary>
    /// Delay between printed reports.
    /// </summary>
    public required TimeSpan PrintCooldown { get; init; }

    /// <summary>
    /// Increments on each append or description edit, so missing updates can be detected.
    /// </summary>
    public required uint HistoryRevision { get; init; }

    /// <summary>
    /// Full archive on opening or resynchronization. Routine updates omit it.
    /// </summary>
    public List<MicroFiberAnalyzerHistoryEntry>? History { get; init; }

    /// <summary>
    /// A single newly completed analysis, sent with the resulting capsule state.
    /// </summary>
    public MicroFiberAnalyzerHistoryEntry? AddedSample { get; init; }

    /// <summary>
    /// An edit to an existing record, without resending the immutable traces.
    /// </summary>
    public MicroFiberDescriptionUpdate? DescriptionUpdate { get; init; }

    /// <summary>
    /// Whether the analyzer is processing the physically inserted capsule.
    /// </summary>
    public required bool IsAnalyzing { get; init; }

    /// <summary>
    /// When the current analysis started.
    /// </summary>
    public required TimeSpan AnalysisStartedAt { get; init; }

    /// <summary>
    /// When the current analysis will finish if the capsule stays inserted.
    /// </summary>
    public required TimeSpan AnalysisFinishAt { get; init; }

    /// <summary>
    /// The physical capsule targeted by analysis and ejection requests.
    /// </summary>
    public required MicroFiberCapsuleId? PendingCapsule { get; init; }

    /// <summary>
    /// The scanned item's name on the inserted sample, without revealing its unanalyzed material evidence.
    /// </summary>
    public string PendingSourceName { get; init; } = string.Empty;

    /// <summary>
    /// Collection mode of the filled capsule currently in the analyzer.
    /// </summary>
    public MicroFiberScannerMode PendingMode { get; init; }

    /// <summary>
    /// Elapsed round time when the inserted sample was taken.
    /// </summary>
    public TimeSpan PendingCollectedAt { get; init; }

    /// <summary>
    /// Whether a valid linked copier is ready to print a report.
    /// </summary>
    public required PhotocopierReportStatus PrinterStatus { get; init; }
}

/// <summary>
/// Updates printer availability without retransmitting private sample history.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerPrinterMessage(
    PhotocopierReportStatus status,
    TimeSpan printReadyAt) : BoundUserInterfaceMessage
{
    public readonly PhotocopierReportStatus Status = status;
    public readonly TimeSpan PrintReadyAt = printReadyAt;
}

/// <summary>
/// Requests a full snapshot on opening the analyzer or after missing a history update.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerRequestResultsMessage : BoundUserInterfaceMessage
{
}

/// <summary>
/// Requests removal of the capsule from the analyzer into the user's hands.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerEjectMessage(MicroFiberCapsuleId? capsule, bool clear = false)
    : BoundUserInterfaceMessage
{
    /// <summary>
    /// The capsule shown when the user requested ejection.
    /// </summary>
    public readonly MicroFiberCapsuleId? Capsule = capsule;

    /// <summary>
    /// Discard the pending sample without analyzing it before returning the capsule.
    /// </summary>
    public readonly bool Clear = clear;
}

/// <summary>
/// Starts processing the specified insertion of a physical capsule.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerAnalyzeMessage(MicroFiberCapsuleId? capsule) : BoundUserInterfaceMessage
{
    public readonly MicroFiberCapsuleId? Capsule = capsule;
}

/// <summary>
/// Edits a completed analysis only if the stored description has not changed since editing began.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerSetDescriptionMessage(int sampleId, uint expectedRevision, string description)
    : BoundUserInterfaceMessage
{
    public readonly int SampleId = sampleId;
    public readonly uint ExpectedRevision = expectedRevision;
    public readonly string Description = description;
}

/// <summary>
/// Identifies a stored sample and the description version the operator reviewed.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct MicroFiberSampleRevision(int SampleId, uint DescriptionRevision);

/// <summary>
/// Requests a paper report of a completed analysis at the specified revision.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerPrintMessage(MicroFiberSampleRevision sample) : BoundUserInterfaceMessage
{
    public readonly MicroFiberSampleRevision Sample = sample;
}

/// <summary>
/// Requests a comparison report only if both samples still have the reviewed descriptions.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberAnalyzerPrintComparisonMessage(
    MicroFiberSampleRevision first,
    MicroFiberSampleRevision second) : BoundUserInterfaceMessage
{
    public readonly MicroFiberSampleRevision First = first;
    public readonly MicroFiberSampleRevision Second = second;
}
