// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.FixedPoint;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.LimitationRevive;

/// <summary>
/// Revive state of a person carried by their extracted brain, so a brain transplant doesn't reset deaths and brain damage.
/// The clinical death timer keeps going while the brain is outside a body, it is caught up when the brain is inserted.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class BrainReviveStateComponent : Component
{
    [DataField]
    public int DeathCounter;

    [DataField]
    public TimeSpan? DamageCountingTime;

    [DataField]
    public FixedPoint2 CerebralDamage;

    /// <summary>
    /// When the brain left the body.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan RemovedAt;
}
