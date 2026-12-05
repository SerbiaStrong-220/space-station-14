// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.MetalDetector;

/// <summary>Appearance keys of the metal detector gate.</summary>
[Serializable, NetSerializable]
public enum MetalDetectorVisuals : byte
{
    State,
}

/// <summary>Sprite state shown by the metal detector gate.</summary>
[Serializable, NetSerializable]
public enum MetalDetectorVisualState : byte
{
    /// <summary>Normal operation, contraband is reported.</summary>
    Normal,

    /// <summary>Alarm after contraband was detected.</summary>
    Alarm,

    /// <summary>Electric discharge shown while the secret mode electrocutes a visitor.</summary>
    Secret,

    /// <summary>The gate has no power: the lights burn amber and the sensor does not work.</summary>
    NoPower,

    /// <summary>The lights are off: the gate is switched off, out of power for too long or its light wires are cut.</summary>
    Off,
}
