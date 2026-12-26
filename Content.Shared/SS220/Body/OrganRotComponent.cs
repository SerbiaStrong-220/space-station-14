// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Body;

/// <summary>
/// An organ that rots out of a body. It gets <see cref="Atmos.Rotting.PerishableComponent"/> only when extracted and loses it when inserted,
/// so the organs inside bodies cost nothing to the rot updates.
/// </summary>
[RegisterComponent]
public sealed partial class OrganRotComponent : Component
{
    /// <summary>
    /// How long the organ takes to rot out of a body.
    /// </summary>
    [DataField]
    public TimeSpan RotAfter = TimeSpan.FromMinutes(10);
}
