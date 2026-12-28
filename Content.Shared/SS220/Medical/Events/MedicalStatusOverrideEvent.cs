// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Medical.Events;

/// <summary>
/// Allows medical readers to override reported vital status without changing mob state.
/// </summary>
[ByRefEvent]
public record struct MedicalStatusOverrideEvent(bool ReportsDead = false);
