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
}
