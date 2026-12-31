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
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public int Reserve = 500000;

    [DataField]
    public Dictionary<string, int> Grants = [];

    [DataField]
    public Dictionary<ProtoId<JobPrototype>, int> Salaries = [];

    [DataField]
    public HashSet<ProtoId<JobPrototype>> CargoJobs = [];

    /// <summary>
    /// Original fixed cash loadouts for stations that have never had an operational bank.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, int> LegacyStartingCash = [];

    /// <summary>
    /// Opening assets as a percentage of one base salary, before random variation.
    /// </summary>
    [DataField]
    public int StartingAssetsPercent = 100;

    /// <summary>
    /// Symmetric random percentage applied to opening assets, including both endpoints.
    /// </summary>
    [DataField]
    public int StartingAssetsVariationPercent = 20;

    /// <summary>
    /// Minimum base used for opening assets of employees funded by the variable cargo wage.
    /// </summary>
    [DataField]
    public int StartingAssetsCargoMinimum = 100;

    /// <summary>
    /// Maximum share of the initial payroll fund available for opening assets; protects the same share for wages.
    /// </summary>
    [DataField]
    public int StartingAssetsBudgetPercent = 10;

    /// <summary>
    /// Thousandths of the current available cargo budget per employee, before multiplier.
    /// </summary>
    [DataField]
    public int CargoPermille = 1;
}
