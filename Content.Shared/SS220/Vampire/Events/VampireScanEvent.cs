// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Vampire.Events;

/// <summary>
/// Medical readers can report a corpse without changing the living body's mob state.
/// </summary>
[ByRefEvent]
public record struct VampireScanEvent(bool Lifeless = false);
