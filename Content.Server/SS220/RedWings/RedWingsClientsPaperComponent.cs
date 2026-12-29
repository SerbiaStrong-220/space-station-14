// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Random;
using Robust.Shared.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Content.Shared.SS220.RedWings;

namespace Content.Server.SS220.RedWings;

[RegisterComponent]
public sealed partial class RedWingsClientPaperComponent : Component
{
    [DataField]
    public int ClientAmount = 4;

    [DataField]
    public ProtoId<DepartmentPrototype>[] ForbiddenDepartment = [];

    [DataField]
    public ProtoId<SpeciesPrototype>[] ForbiddenSpecies = [];

    [DataField(required: true)]
    public ProtoId<WeightedRandomPrototype> InsuranceTiers = "RedWingsInsuranceTiers";
}
