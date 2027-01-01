// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// Selects surface traces or the scanned item's own microfiber sample.
/// </summary>
[Serializable, NetSerializable]
public enum MicroFiberScannerMode : byte
{
    SurfaceTraces,
    OwnSample,
}

/// <summary>
/// A portable scanner that produces physical microfiber samples for the analyzer.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MicroFiberScannerComponent : Component
{
    /// <summary>
    /// Whether to collect deposited traces or the target's own identity.
    /// </summary>
    [DataField, AutoNetworkedField]
    public MicroFiberScannerMode Mode;

    /// <summary>
    /// Server-side scan to cancel as soon as the collection mode changes.
    /// </summary>
    public DoAfterId? ActiveScan;

    /// <summary>
    /// Sound played while the scanner collects a sample.
    /// </summary>
    [DataField]
    public SoundSpecifier? SoundScan;

    /// <summary>
    /// Server-side audio stream owned by the active scan.
    /// </summary>
    public EntityUid? ScanStream;

    /// <summary>
    /// Time required to scan a target.
    /// </summary>
    [DataField]
    public TimeSpan ScanDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Slot holding the empty capsule during collection.
    /// </summary>
    [DataField]
    public string SampleSlot = "sampleSlot";
}
