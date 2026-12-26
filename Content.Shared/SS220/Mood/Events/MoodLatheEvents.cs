// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Mood.Events;

[ByRefEvent]
public record struct MoodLatheQueueEvent(EntityUid Lathe, bool Cancelled = false,
    float SavingChance = 0f, float SavingFraction = 0f);

[ByRefEvent]
public readonly record struct MoodLatheCompletedEvent(EntityUid? Initiator,
    Dictionary<ProtoId<MaterialPrototype>, int> PaidMaterials, float SavingChance, float SavingFraction);
