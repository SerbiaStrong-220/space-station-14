// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Vampire.Events;

[Serializable, NetSerializable]
public sealed partial class VampireSipDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Represents only the prey's private progress indicator; it has no gameplay effect.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VampirePreyProgressEvent : SimpleDoAfterEvent;
