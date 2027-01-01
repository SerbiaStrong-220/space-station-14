// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Audio;

/// <summary>
/// Makes an obstacle acoustically transparent, or exempts an emitter/listener from occlusion.
/// On a grid/map, applies to its colliders and emitters/listeners. Does not extend sound or speech range.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class IgnoreSoundOcclusionComponent : Component
{
}
