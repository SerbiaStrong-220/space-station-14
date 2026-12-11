// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.CrewManifest;

/// <summary>
///     An entry for a synthetic (borg or station AI) in the crew manifest.
/// </summary>
[Serializable, NetSerializable]
public sealed class SyntheticManifestEntry(
    string name,
    string? chassisName,
    ProtoId<JobIconPrototype>? jobIcon)
{
    public string Name { get; } = name;

    /// <summary>
    ///     Localized borg chassis name. Station AI entries have no chassis.
    /// </summary>
    public string? ChassisName { get; } = chassisName;

    /// <summary>
    ///     Job icon prototype displayed for this synthetic.
    /// </summary>
    public ProtoId<JobIconPrototype>? JobIcon { get; } = jobIcon;
}
