// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Silicons.StationAi;

[Serializable, NetSerializable]
public enum StationAiEyeSpeedUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class StationAiEyeSpeedState(float speed, float? standardSpeed, uint requestId) : BoundUserInterfaceState
{
    public float Speed { get; } = speed;
    public float? StandardSpeed { get; } = standardSpeed;
    public uint RequestId { get; } = requestId;

    public override bool Equals(object? obj)
    {
        return obj is StationAiEyeSpeedState other &&
            RequestId == other.RequestId &&
            Speed.Equals(other.Speed) &&
            StandardSpeed == other.StandardSpeed;
    }

    public override int GetHashCode() => HashCode.Combine(Speed, StandardSpeed, RequestId);
}

[Serializable, NetSerializable]
public sealed class StationAiSetEyeSpeedMessage(float speed, uint requestId) : BoundUserInterfaceMessage
{
    public float Speed { get; } = speed;
    public uint RequestId { get; } = requestId;
}
