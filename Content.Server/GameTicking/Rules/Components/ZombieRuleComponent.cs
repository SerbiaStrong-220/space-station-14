using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Rules.Components;

[RegisterComponent, Access(typeof(ZombieRuleSystem))]
public sealed partial class ZombieRuleComponent : Component
{
    //SS220-zombie-outbreak-progression: the persistent progression rule owns the next round-end check.

    /// <summary>
    /// The amount of time between each check for the end of the round.
    /// </summary>
    [DataField]
    public TimeSpan EndCheckDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// After this amount of the crew become zombies, the shuttle will be automatically called.
    /// </summary>
    [DataField]
    public float ZombieShuttleCallPercentage = 0.7f;
    //SS220-zombie-outbreak-progression begin
    /// <summary>
    /// Whether a stalled, still-active outbreak may offer a limited reinforcement ghost role.
    /// </summary>
    [DataField]
    public bool ReinforcementsEnabled = true;
    //SS220-zombie-outbreak-progression end
}
