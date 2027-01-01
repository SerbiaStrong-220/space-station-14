// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See Content.Shared/SS220/Actions/NOTICE.CrystallEdge.md.

using System.Numerics;
using Content.Shared.SS220.Actions;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Actions;

/// <summary>
/// Renders the server-replicated current timeline motion without replaying expired keyframes.
/// </summary>
public sealed partial class ActionTimelineMotionSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActionTimelineStoppedEvent>(OnTimelineStopped);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<ActiveActionTimelineComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var timeline, out var sprite))
        {
            var elapsed = _timing.CurTime - timeline.MotionStartedAt;
            if (timeline.MotionDuration <= TimeSpan.Zero || elapsed >= timeline.MotionDuration)
            {
                StopMotion(uid);
                continue;
            }

            var motion = EnsureComp<ActionTimelineMotionComponent>(uid);
            // Do not overwrite another system's change to the sprite offset.
            if (motion.LastAppliedOffset is not { } last || sprite.Offset != last)
            {
                motion.OriginalOffset = sprite.Offset;
            }

            var progress = Math.Clamp((float) (elapsed / timeline.MotionDuration), 0f, 1f);
            var weight = progress <= 0.4f ? progress / 0.4f : (1f - progress) / 0.6f;
            var offset = motion.OriginalOffset + timeline.MotionOffset * weight;
            if (sprite.Offset != offset)
            {
                _sprite.SetOffset((uid, sprite), offset);
            }

            motion.LastAppliedOffset = offset;
        }
    }

    private void OnTimelineStopped(ref ActionTimelineStoppedEvent args)
    {
        StopMotion(args.Performer);
    }

    private void StopMotion(EntityUid uid)
    {
        if (!TryComp<ActionTimelineMotionComponent>(uid, out var motion))
        {
            return;
        }

        if (!TerminatingOrDeleted(uid) && TryComp(uid, out SpriteComponent? sprite) &&
            motion.LastAppliedOffset == sprite.Offset)
        {
            _sprite.SetOffset((uid, sprite), motion.OriginalOffset);
        }

        RemComp(uid, motion);
    }
}

/// <summary>Client-only baseline and last offset applied by the active timeline animation.</summary>
[RegisterComponent, Access(typeof(ActionTimelineMotionSystem))]
public sealed partial class ActionTimelineMotionComponent : Component
{
    public Vector2 OriginalOffset;
    public Vector2? LastAppliedOffset;
}