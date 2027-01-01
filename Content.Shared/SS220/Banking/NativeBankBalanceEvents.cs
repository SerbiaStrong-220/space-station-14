// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Banking;

/// <summary>
/// Requests the balance limit for native station procurement accounts.
/// Legacy stations keep the native integer limit until a working bank joins the network.
/// </summary>
[ByRefEvent]
public record struct NativeBankBalanceLimitEvent(int MaximumBalance);

/// <summary>
/// Reports revenue which could not be credited because a native account reached its balance limit.
/// </summary>
[ByRefEvent]
public record struct NativeBankRevenueRejectedEvent(ProtoId<CargoAccountPrototype> Account, long Amount, bool Handled = false);
