// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Damage;

namespace Content.Shared.SS220.FieldShield;

/// <summary>
/// Raised on the target of an explicitly classified direct attack before resistances.
/// Subscribers may replace the damage specifier; the caller applies the result once.
/// </summary>
[ByRefEvent]
public record struct DirectAttackDamageEvent(DamageSpecifier Damage);
