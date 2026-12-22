// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Storage.Components;

/// <summary>
/// Appearance keys for one-time containers; visualizers map them to the closed and used sprite states.
/// </summary>
[Serializable, NetSerializable]
public enum SingleUseStorageVisuals : byte
{
    /// <summary>Boolean appearance value set after an empty container completes its lifetime.</summary>
    Used,
}
