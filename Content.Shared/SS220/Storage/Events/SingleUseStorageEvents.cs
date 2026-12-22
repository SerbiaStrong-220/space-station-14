// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Storage.Events;

/// <summary>
/// Raised on an empty single-use storage before marking it used, clearing its grid and changing its appearance.
/// Cancelling preserves its current state but does not permit inserting new contents.
/// </summary>
/// <param name="Cancelled">
/// Set true to veto completion. Extracted items are not restored and insertion remains forbidden.
/// </param>
[ByRefEvent]
public record struct SingleUseStorageUseAttemptEvent(bool Cancelled = false);

/// <summary>
/// Raised on storage before insertion eligibility checks and actual insertion, including stack merging.
/// Cancelling prevents that insertion operation.
/// </summary>
/// <remarks>
/// Raised on the target storage by both CanInsert and Insert; subscribers must not perform one-time side effects
/// or assume one event per player action. The event also guards insertion that would only merge an existing stack.
/// </remarks>
/// <param name="Item">Entity being checked or inserted; may be a stack.</param>
/// <param name="Cancelled">Set true to reject the current eligibility check or insertion operation.</param>
[ByRefEvent]
public record struct StorageInsertAttemptEvent(EntityUid Item, bool Cancelled = false);
