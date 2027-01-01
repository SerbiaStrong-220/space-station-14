// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.Magic;

/// <summary>Raised on the book after transferring permanent actions to the reader's mind.</summary>
[ByRefEvent]
public readonly record struct SpellbookLearnedEvent(EntityUid Reader, EntityUid Mind);
