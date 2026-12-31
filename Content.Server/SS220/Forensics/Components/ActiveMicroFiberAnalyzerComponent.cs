// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Forensics.Components;

/// <summary>
/// Keeps the analyzer in the update loop while a sample is being processed or a history snapshot is pending.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ActiveMicroFiberAnalyzerComponent : Component
{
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
    /// Active audio stream owned by the current analysis.
    /// </summary>
    public EntityUid? AnalysisStream;

    /// <summary>
    /// The single operator waiting for a full snapshot after the cooldown.
    /// </summary>
    public EntityUid? PendingSnapshotActor;
}
