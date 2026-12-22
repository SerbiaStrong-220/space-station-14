// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Mood.Components;

[Serializable, NetSerializable]
public enum MoodLevel : byte
{
    Depressed,

    VerySad,

    Sad,

    Down,

    Indifferent,

    Content,

    Happy,

    VeryHappy,

    Ecstatic,
}

[Serializable, NetSerializable]
public enum SanityLevel : byte
{
    Insane,

    Crazy,

    Unstable,

    Disturbed,

    Neutral,

    Great,
}
