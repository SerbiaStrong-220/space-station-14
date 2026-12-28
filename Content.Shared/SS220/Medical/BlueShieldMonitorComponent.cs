// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Medical;

[RegisterComponent]
public sealed partial class BlueShieldMonitorComponent : Component
{
    /// <summary>
    ///     Job prototype IDs considered high clearance. Always shown on the Blue Shield monitor.
    /// </summary>
    /// <remarks>
    ///     Matched against two sources: the job role on the person's mind (server-assigned, unforgeable)
    ///     and the JobPrototype of their ID card, but only when the card is not an agent ID card.
    ///     For agent ID cards, the monitor checks the displayed icon against <see cref="HighClearanceIcons"/>.
    /// </remarks>
    [DataField]
    public HashSet<ProtoId<JobPrototype>> HighClearanceProtos =
    [
        "Captain",
        "HeadOfPersonnel",
        "ChiefEngineer",
        "ChiefMedicalOfficer",
        "HeadOfSecurity",
        "Quartermaster",
        "ResearchDirector",
        "BlueShield",
        "NanoTrasenRepresentative",
    ];

    /// <summary>
    ///     Icons from <see cref="HighClearanceProtos"/> cached on the server to identify disguised agents.
    /// </summary>
    public HashSet<ProtoId<JobIconPrototype>> HighClearanceIcons = [];

    /// <summary>
    ///     Components that mark a suit sensor as a subdermal tracking implant.
    ///     Only people which are currently implanted with such an implant can be listed as unidentified.
    /// </summary>
    [DataField]
    public EntityWhitelist TrackingImplantWhitelist = new()
    {
        Components = ["SubdermalImplant"],
    };
}
