// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Marks a gate whose temporary reaction sprite or amber emergency glow must be refreshed by
/// <see cref="MetalDetectorSystem.Update"/>. The update loop only visits gates with a pending deadline.
/// </summary>
[RegisterComponent]
public sealed partial class MetalDetectorPendingVisualComponent : Component;
