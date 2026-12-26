// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.MindExtension.Events;

/// <summary>
/// Queries whether a body's former player can still return through the mind trail.
/// Used for examine text only; does not change mind state or grant reentry permission.
/// </summary>
[ByRefEvent]
public record struct MindBodyReturnabilityEvent(bool CanReturn);
