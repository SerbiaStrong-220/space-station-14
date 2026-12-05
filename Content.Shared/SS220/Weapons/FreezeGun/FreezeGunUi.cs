// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Weapons.FreezeGun;

[Serializable, NetSerializable]
public enum FreezeGunUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class FreezeGunBoundUserInterfaceState(int durationSeconds) : BoundUserInterfaceState
{
    public readonly int DurationSeconds = durationSeconds;
}

[Serializable, NetSerializable]
public sealed class FreezeGunSetDurationMessage(int durationSeconds) : BoundUserInterfaceMessage
{
    public readonly int DurationSeconds = durationSeconds;
}
