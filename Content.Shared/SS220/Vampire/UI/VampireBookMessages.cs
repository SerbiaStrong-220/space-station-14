// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Vampire.UI;

[Serializable, NetSerializable]
public sealed class VampireBookRequest : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class VampireBookDataMessage(VampireBookState view) : BoundUserInterfaceMessage
{
    public readonly VampireBookState View = view;
}

/// <summary>
/// The owner's private resource and action status; never replicated as entity state.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct VampireBookState(
    int Experience,
    int RequiredExperience,
    int Knowledge,
    bool Feeding,
    int FeedCooldown,
    bool CanFeed,
    int HypnosisCooldown,
    bool CanHypnotize);
