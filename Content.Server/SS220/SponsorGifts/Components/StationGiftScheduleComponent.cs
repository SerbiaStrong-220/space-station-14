// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.SponsorGifts.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.SponsorGifts.Components;

/// <summary>
/// Per-station periodic spawn settings consumed by <see cref="SponsorGiftSystem"/> during an active round.
/// The system attaches this component to event-eligible stations and respects sponsor_gifts.enabled.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class StationGiftScheduleComponent : Component
{
    /// <summary>
    /// Delay before the first batch and between subsequent batches. Zero or negative disables this station's
    /// schedule. Enabling the global CVar again starts a fresh full interval instead of catching up missed batches.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(20);

    /// <summary>
    /// Maximum number of entities in one batch on this station. No entities spawn when zero or negative;
    /// a batch ends early if the placement system cannot find another permitted tile.
    /// </summary>
    [DataField]
    public int Count = 4;

    /// <summary>
    /// Entity prototype spawned for each entry in a batch. Its own initialization determines its contents;
    /// the station placement system is not coupled to sponsor rewards or to storage behavior.
    /// </summary>
    [DataField]
    public EntProtoId Prototype = "SponsorStationGift";

    /// <summary>
    /// Absolute game-time deadline for the next batch, not a countdown. Reset on station/round initialization
    /// and when periodic gifts are re-enabled; normal successful scheduling advances it by Interval.
    /// Serialized relative to game time and shifted on unpause so paused time does not consume the interval.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoPausedField]
    public TimeSpan NextSpawn;

    /// <summary>
    /// Reward weights prepared for the currently executing batch only. Cleared after the batch and on
    /// prototype reload; manual gifts outside a batch always build their pool from current prototypes.
    /// </summary>
    public Dictionary<EntProtoId, float>? PreparedRewardWeights;

    /// <summary>Exclusions associated with the prepared pool; gifts with different exclusions cannot reuse it.</summary>
    public HashSet<EntProtoId>? PreparedRewardExclusions;
}
