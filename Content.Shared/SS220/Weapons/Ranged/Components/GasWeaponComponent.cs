// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.Atmos;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Weapons.Ranged.Components;

[RegisterComponent]
[NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class GasWeaponComponent : Component
{
    [DataField("tankSlot")]
    public string TankSlotId = "gas_tank";

    /// <summary>
    /// The gas type required by the fictional plasma item.
    /// </summary>
    [DataField]
    public Gas GasType = Gas.Plasma;

    /// <summary>
    /// Gameplay gas cost per accepted ammo unit, not per spread projectile.
    /// </summary>
    [DataField]
    public float GasUsage = 0.142f;

    /// <summary>
    /// Most recently confirmed gas budget, used for client prediction and examine.
    /// </summary>
    [AutoNetworkedField]
    public int AvailableShots;

    [AutoNetworkedField]
    public GasWeaponGasStatus GasStatus;

    /// <summary>
    /// Server-side cooldown for repeated failure feedback.
    /// </summary>
    public TimeSpan NextEmptyFeedback;

    [DataField]
    public bool InternalTank;

    [DataField]
    public TimeSpan FlushTime;
}

[Serializable, NetSerializable]
public enum GasWeaponGasStatus : byte
{
    Empty,
    Contaminated,
    Ready,
}
