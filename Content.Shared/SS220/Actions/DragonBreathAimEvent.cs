// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Updates the aim of an existing dragon breath channel. The server validates the sender,
/// action and channel expiry before accepting the target.
/// </summary>
[Serializable, NetSerializable]
public sealed class DragonBreathAimEvent(NetEntity action, TimeSpan endsAt, NetCoordinates target) : EntityEventArgs
{
    /// <summary>Maximum accepted update frequency; the client uses the same interval for sending.</summary>
    public static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.05);

    public readonly NetEntity Action = action;
    public readonly TimeSpan EndsAt = endsAt;
    public readonly NetCoordinates Target = target;
}
