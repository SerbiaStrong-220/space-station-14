// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Storage;

/// <summary>
/// Local marker for magnets that are enabled and need periodic pickup scans.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ActiveMagnetPickupComponent : Component;
