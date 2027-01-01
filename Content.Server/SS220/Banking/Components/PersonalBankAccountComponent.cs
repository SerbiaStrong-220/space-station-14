// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;
using Robust.Shared.Network;

namespace Content.Server.SS220.Banking.Components;

/// <summary>
/// Round-lifetime employment and credentials belong to the mind, not the body or ID card.
/// Never network or save this component as a player preference.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class PersonalBankAccountComponent : Component
{
    public EntityUid Station;
    public string AccountId = string.Empty;
    public string Pin = string.Empty;
    public NetUserId User;
    public TimeSpan FirstPay;
    public bool EmploymentEnded;
}

/// <summary>
/// Physical bank credential. The server ledger also records the exact currently valid card entity.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class BankCardComponent : Component
{
    public EntityUid Station;
    public string AccountId = string.Empty;
}
