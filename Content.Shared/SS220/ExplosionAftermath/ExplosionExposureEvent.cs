// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Map;

namespace Content.Shared.SS220.ExplosionAftermath;

/// <summary>Raised after damage is applied, carrying local intensity and the actual damage taken.</summary>
[ByRefEvent]
public record struct ExplosionExposureEvent(MapCoordinates Epicenter, float Intensity, EntityUid? Cause, float DamageTaken = 0f)
{
    /// <summary>Null keeps the debris throw; zero blocks it; a positive value requests a mob throw.</summary>
    public float? ThrowDistance;

    /// <summary>Limits the speed added by mob knockback without slowing an already faster entity.</summary>
    public float MaximumThrowSpeed;
}

/// <summary>Raised after explosion knockback changes an eligible mob's velocity.</summary>
[ByRefEvent]
public readonly record struct ExplosionKnockbackEvent;
