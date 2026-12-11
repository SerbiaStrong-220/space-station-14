// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Contraband;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.MetalDetector;

/// <summary>
/// Item prototypes that the metal detector reports as contraband even though they have no
/// <c>ContrabandComponent</c>. Kept as a prototype so the list can grow without touching the code.
/// </summary>
[Prototype]
public sealed partial class MetalDetectorContrabandPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Contraband severities the gate always reports. Restricted gear is checked separately against the
    /// visitor's ID card, minors are ignored.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ContrabandSeverityPrototype>> Severities =
    [
        "Major",
        "GrandTheft",
        "HighlyIllegal",
        "Syndicate",
        "Magical",
    ];

    /// <summary>Item prototypes treated as contraband by the gate.</summary>
    [DataField]
    public HashSet<EntProtoId> Items = [];
}