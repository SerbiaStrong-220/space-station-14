// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Forensics;
using Content.Shared.SS220.Photocopier;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Forensics.Components;

/// <summary>
/// Stores the microfiber analyzer's sample slot, analysis progress, linked copier and private sample history.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MicroFiberAnalyzerComponent : Component
{
    /// <summary>
    /// Stored snapshots of analyzed samples. This runtime history lasts for the lifetime of the analyzer.
    /// </summary>
    public readonly List<MicroFiberAnalyzerHistoryEntry> History = [];

    /// <summary>
    /// Monotonic version of the archive, including edits to existing descriptions.
    /// </summary>
    public uint HistoryRevision;

    /// <summary>
    /// Minimum interval between full history snapshots sent by this analyzer.
    /// </summary>
    [DataField]
    public TimeSpan SnapshotCooldown = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Earliest time the next full snapshot can be sent.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SnapshotReadyAt;

    /// <summary>
    /// The single operator waiting for a full snapshot after the cooldown.
    /// </summary>
    public EntityUid? PendingSnapshotActor;

    /// <summary>
    /// Completed sample to include in the next capsule refresh, whether ejection succeeds or fails.
    /// </summary>
    public MicroFiberAnalyzerHistoryEntry? PendingHistoryEntry;

    /// <summary>
    /// The copier linked to the analyzer's report output port, if any.
    /// </summary>
    public EntityUid? LinkedPhotocopier;

    /// <summary>
    /// Last printer availability sent to users of the private interface.
    /// </summary>
    public PhotocopierReportStatus PrinterStatus;

    /// <summary>
    /// The slot accepting a microfiber sample capsule.
    /// </summary>
    [DataField]
    public string SampleSlot = "sampleSlot";

    /// <summary>
    /// Distinguishes successive uses of the same physical capsule in this analyzer.
    /// </summary>
    public uint Insertion;

    /// <summary>
    /// How long it takes to record a sample and return the empty capsule.
    /// </summary>
    [DataField]
    public TimeSpan AnalysisDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The physical capsule whose analysis is currently running, if any.
    /// </summary>
    public EntityUid? AnalyzingCapsule;

    /// <summary>
    /// Operator to return the capsule to if still at the analyzer.
    /// </summary>
    public EntityUid? Analyst;

    /// <summary>
    /// When the current analysis started.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan AnalysisStartedAt;

    /// <summary>
    /// When the current analysis can finish.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan AnalysisFinishAt;

    /// <summary>
    /// The paper used for printed reports.
    /// </summary>
    [DataField]
    public EntProtoId MachineOutput = "MicroFiberReportPaper";

    /// <summary>
    /// The separate paper used for reports comparing two completed samples.
    /// </summary>
    [DataField]
    public EntProtoId ComparisonOutput = "MicroFiberComparisonReportPaper";

    /// <summary>
    /// Delay between printed reports.
    /// </summary>
    [DataField]
    public TimeSpan PrintCooldown = TimeSpan.FromSeconds(5);

    /// <summary>
    /// When the printer can produce another report.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan PrintReadyAt;

    /// <summary>
    /// Sound played while this analyzer is processing a sample.
    /// </summary>
    [DataField]
    public SoundSpecifier? SoundAnalysis;

    /// <summary>
    /// Active audio stream owned by the current analysis.
    /// </summary>
    public EntityUid? AnalysisStream;

    /// <summary>
    /// One-shot signal played after an analysis is saved to history.
    /// </summary>
    [DataField]
    public SoundSpecifier? SoundComplete;

    /// <summary>
    /// Sound played when an analysis is interrupted.
    /// </summary>
    [DataField]
    public SoundSpecifier SoundDeny = new SoundPathSpecifier("/Audio/Machines/custom_deny.ogg");
}
