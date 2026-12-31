// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.GameTicking.Rules;

namespace Content.Server.SS220.Zombies;

/// <summary>
/// Keeps the outbreak progression active independently of the short-lived event that selected the infected.
/// Does not select antagonists or duplicate their round-end report.
/// </summary>
[RegisterComponent, Access(typeof(ZombieRuleSystem))]
public sealed partial class ZombieOutbreakProgressionRuleComponent : Component
{
    public TimeSpan EndCheckDelay;
    public float ZombieShuttleCallPercentage;
    public bool ReinforcementsEnabled;
}
