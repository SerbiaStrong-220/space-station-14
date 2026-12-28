// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.GameTicking.Rules;

namespace Content.Server.SS220.Zombies;

/// <summary>
/// Represents a temporary, single-use offer to join an active outbreak as a ghost role.
/// </summary>
[RegisterComponent, Access(typeof(ZombieRuleSystem))]
public sealed partial class ZombieOutbreakReinforcementComponent : Component
{
    public EntityUid? Rule;
    public TimeSpan ExpiresAt;
    public bool Claimed;
}
