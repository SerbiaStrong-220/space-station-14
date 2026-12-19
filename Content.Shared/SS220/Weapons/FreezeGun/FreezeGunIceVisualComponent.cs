// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Weapons.FreezeGun;

[RegisterComponent, NetworkedComponent]
public sealed partial class FreezeGunIceVisualComponent : Component
{
    /// <summary>The transparent opening of the RSI, in world units at scale 1.</summary>
    [DataField]
    public Vector2 InnerSize = new(1f, 1.5f);

    [DataField]
    public float Padding = 0.0625f;
}
