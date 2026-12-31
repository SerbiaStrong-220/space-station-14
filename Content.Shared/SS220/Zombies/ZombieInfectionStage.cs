// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Zombies;

/// <summary>
/// Medical result, intentionally omitting antagonist role, immunity and incubation timers.
/// </summary>
[Serializable, NetSerializable]
public enum ZombieInfectionStage : byte
{
    None,
    Incubating,
    Symptomatic,
    Advanced,
    Transformed,
}

public static class ZombieInfectionStageExtensions
{
    public static LocId GetLocId(this ZombieInfectionStage stage) => stage switch
    {
        ZombieInfectionStage.Incubating => "zombie-diagnosis-incubating",
        ZombieInfectionStage.Symptomatic => "zombie-diagnosis-symptomatic",
        ZombieInfectionStage.Advanced => "zombie-diagnosis-advanced",
        ZombieInfectionStage.Transformed => "zombie-diagnosis-transformed",
        _ => "zombie-diagnosis-negative",
    };
}
