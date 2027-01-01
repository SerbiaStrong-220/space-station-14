// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
namespace Content.Server.SS220.Shower;

/// <summary>
///     Marks a running shower, so the spray update goes over running showers only.
/// </summary>
[RegisterComponent, Access(typeof(ShowerSystem))]
public sealed partial class ActiveShowerComponent : Component;
