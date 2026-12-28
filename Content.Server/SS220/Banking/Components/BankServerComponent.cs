// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;

namespace Content.Server.SS220.Banking.Components;

/// <summary>
/// Physical availability gate for the bank ledger of the station it is installed on.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class BankServerComponent : Component
{
    public bool LastOperational;
}
