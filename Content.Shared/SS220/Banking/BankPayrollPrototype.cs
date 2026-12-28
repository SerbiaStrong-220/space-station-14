// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Banking;

/// <summary>
/// Round-start operating grants and periodic pay rates, adjustable during playtests.
/// </summary>
[Prototype]
public sealed partial class BankPayrollPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public int Reserve = 500000;
    [DataField] public Dictionary<string, int> Grants = new();
    [DataField] public Dictionary<ProtoId<JobPrototype>, int> Salaries = new();
    [DataField] public HashSet<ProtoId<JobPrototype>> CargoJobs = new();
    /// <summary>
    /// Thousandths of the current available cargo budget per employee, before multiplier.
    /// </summary>
    [DataField] public int CargoPermille = 1;
}
