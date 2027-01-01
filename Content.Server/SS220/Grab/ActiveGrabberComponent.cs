// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Grab;

/// <summary>
/// Marks a grabber whose target position needs server-side correction each tick.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ActiveGrabberComponent : Component
{
}
