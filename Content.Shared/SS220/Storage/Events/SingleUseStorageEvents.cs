// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Storage.Events;

/// <summary>
/// Raised on an empty single-use storage before marking it used, clearing its grid and changing its appearance.
/// Cancelling preserves its current state but does not permit inserting new contents.
/// </summary>
[ByRefEvent]
public record struct SingleUseStorageUseAttemptEvent(bool Cancelled = false);

/// <summary>
/// Raised on storage before insertion eligibility checks and actual insertion, including stack merging.
/// Cancelling prevents that insertion operation.
/// </summary>
[ByRefEvent]
public record struct StorageInsertAttemptEvent(EntityUid Item, bool Cancelled = false);
