// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// Requests a collection mode from the scanner's radial menu.
/// </summary>
[Serializable, NetSerializable]
public sealed class MicroFiberScannerSetModeMessage(MicroFiberScannerMode mode) : BoundUserInterfaceMessage
{
    /// <summary>
    /// The requested collection mode.
    /// </summary>
    public readonly MicroFiberScannerMode Mode = mode;
}
