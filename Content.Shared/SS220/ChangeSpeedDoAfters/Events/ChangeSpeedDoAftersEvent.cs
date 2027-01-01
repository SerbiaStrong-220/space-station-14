using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.ChangeSpeedDoAfters.Events;

[ByRefEvent]
public record struct BeforeDoAfterCompleteEvent(DoAfterArgs Args, bool Cancel = false);

/// <summary>
/// Raised when a scheduled trait failure becomes due for an active do-after.
/// </summary>
[ByRefEvent]
public record struct DoAfterTraitFailureEvent(ushort Index, bool Cancel = false);

/// <summary>
/// This event raised only on start DoAfter
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BeforeDoAfterStartEvent : EntityEventArgs
{
    public DoAfterArgs Args;
    public ushort Id;
    public bool ShouldCancel = false;

    /// <summary>Elapsed time at which this attempt fails, if a trait scheduled a failure.</summary>
    [NonSerialized]
    public TimeSpan? TraitFailureDelay;

    public BeforeDoAfterStartEvent(DoAfterArgs args, ushort id)
    {
        Args = args;
        Id = id;
    }
}
