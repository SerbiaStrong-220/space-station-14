// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Alert;

namespace Content.Client.Alerts;

/// <summary>
/// Requests additional text for an alert's tooltip from the local player's entity when hovered.
/// </summary>
[ByRefEvent]
public record struct GetAlertTooltipDescriptionEvent(AlertPrototype Alert, string? ExtraDescription = null);
