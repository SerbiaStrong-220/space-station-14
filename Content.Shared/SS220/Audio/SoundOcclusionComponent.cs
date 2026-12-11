// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Audio;

/// <summary>
/// Acoustic occlusion per metre of solid material along the listener-to-source ray.
/// The component makes hard, collidable fixtures block sound regardless of their collision layer.
/// This is an artistic coefficient for the engine's gain and low-pass filter, not a measured transmission loss.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SoundOcclusionComponent : Component
{
    [DataField, AutoNetworkedField]
    public float OcclusionPerMeter = 1f;
}
