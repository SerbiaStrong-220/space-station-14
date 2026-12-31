using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Zombies;

/// <summary>
/// This is used for a zombie that cannot be cured by any methods. Gives a succumb to zombie infection action.
/// </summary>
/// <remarks> We don't network this component for anti-cheat purposes.</remarks>
[RegisterComponent, AutoGenerateComponentPause] //SS220-zombie-self-delay
public sealed partial class IncurableZombieComponent : Component
{
    [DataField]
    public EntProtoId ZombifySelfActionPrototype = "ActionTurnUndead";

    [DataField]
    public EntityUid? Action;

    //SS220-zombie-self-delay begin
    /// <summary>
    /// Time after initial infection before the player may voluntarily transform.
    /// </summary>
    [DataField]
    public TimeSpan VoluntaryConversionDelay = TimeSpan.FromMinutes(5);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoPausedField]
    public TimeSpan VoluntaryConversionAvailableAt;
    //SS220-zombie-self-delay end
}
