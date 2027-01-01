// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Inventory;

namespace Content.Shared.SS220.Grab;

/// <summary>
/// Checks equipped items for protection against a grab attempt.
/// </summary>
[ByRefEvent]
public record struct GrabAttemptEvent(bool Cancelled = false) : IInventoryRelayEvent
{
    SlotFlags IInventoryRelayEvent.TargetSlots => SlotFlags.WITHOUT_POCKET;
}
