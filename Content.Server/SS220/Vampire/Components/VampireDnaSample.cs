// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Components;

/// <summary>
/// Server-only appearance and forensic identity, never an entity, mind, item or role.
/// Stores independent copies of native visual profiles and actual applied markings for future Mask use.
/// </summary>
public sealed record VampireDnaSample(
    string Name,
    ProtoId<SpeciesPrototype> Species,
    Sex Sex,
    Gender Gender,
    int Age,
    string? Dna,
    string? Fingerprint,
    Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData> OrganProfiles,
    Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Markings);
