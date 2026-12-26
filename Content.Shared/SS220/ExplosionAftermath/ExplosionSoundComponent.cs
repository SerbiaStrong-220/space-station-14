// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.ExplosionAftermath;

/// <summary>Lets the blast finish playing while the listener's other game sounds are muted.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ExplosionSoundComponent : Component;
