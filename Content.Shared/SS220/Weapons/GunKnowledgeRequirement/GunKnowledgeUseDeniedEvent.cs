// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Weapons.GunKnowledgeRequirement;

/// <summary>Raised locally on a weapon when missing knowledge prevents a shot.</summary>
[ByRefEvent]
public readonly record struct GunKnowledgeUseDeniedEvent(EntityUid User, bool UseKey);
