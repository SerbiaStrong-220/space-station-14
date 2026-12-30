// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Frozen;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Frozen;

public sealed partial class FrozenSystem : SharedFrozenSystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Freezes the target, replacing any remaining freeze duration.</summary>
    public bool TryFreeze(EntityUid target, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero || TerminatingOrDeleted(target))
            return false;

        EnsureComp<FrozenComponent>(target).EndTime = _timing.CurTime + duration;
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<FrozenComponent>();
        while (query.MoveNext(out var uid, out var frozen))
        {
            if (frozen.EndTime <= _timing.CurTime)
                RemComp<FrozenComponent>(uid);
        }
    }
}
