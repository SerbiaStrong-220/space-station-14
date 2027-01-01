// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.CruiseControl;

/// <summary>
/// Stores the gyroscope power setting for a shuttle grid.
/// Higher power increases the maximum angular velocity and angular acceleration of the shuttle.
/// Lowering power while the shuttle is rotating slows it down to the new limit, so the slider can be used as a brake.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShuttleGyroPowerComponent : Component
{
    /// <summary>
    /// Minimum gyroscope power that can be set with the console slider.
    /// </summary>
    public const float MinPower = 0.1f;

    /// <summary>
    /// Maximum gyroscope power that can be set with the console slider.
    /// </summary>
    public const float MaxPower = 20f;

    /// <summary>
    /// Power used when the component is missing or has not been configured.
    /// </summary>
    public const float DefaultPower = MaxPower;

    /// <summary>
    /// Maximum angular velocity of a shuttle in degrees per second at maximum power.
    /// Additional gyroscopes on the same grid do not increase this limit.
    /// </summary>
    public const float MaxAngularVelocityDegrees = 200f;

    /// <summary>
    /// Time in seconds the gyroscope needs to reach its maximum angular velocity.
    /// Also defines the maximum angular acceleration for the current power setting.
    /// </summary>
    public const float AccelerationTimeSeconds = 2f;

    /// <summary>
    /// Current gyroscope power.
    /// </summary>
    [DataField, AutoNetworkedField, ViewVariables]
    public float Power = DefaultPower;
}
