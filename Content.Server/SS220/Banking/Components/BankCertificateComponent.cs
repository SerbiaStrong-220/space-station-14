// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;

namespace Content.Server.SS220.Banking.Components;

/// <summary>
/// Represents a bearer certificate redeemable once for its server-owned face value.
/// </summary>
[RegisterComponent, Access(typeof(BankCertificateSystem))]
public sealed partial class BankCertificateComponent : Component
{
    [DataField(required: true)]
    public int Amount;

    /// <summary>
    /// A cosmetic counterfeit with the same displayed face value, but no redeemable funds.
    /// </summary>
    [DataField]
    public bool Counterfeit;

    [DataField]
    public bool Redeemed;
}
