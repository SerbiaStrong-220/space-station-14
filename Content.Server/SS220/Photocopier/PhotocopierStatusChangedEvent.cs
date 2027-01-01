// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Photocopier;

/// <summary>
/// A linked copier's power, toner or print queue changed. Raised on its linked sources.
/// </summary>
[ByRefEvent]
public readonly record struct PhotocopierStatusChangedEvent(EntityUid Copier);
