// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared.SS220.Actions;

/// <summary>
/// Active cast state on the performer. Only presentation and movement state are replicated.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(ActionTimelineSystem))]
public sealed partial class ActiveActionTimelineComponent : Component
{
    [AutoNetworkedField]
    public float MovementMultiplier = 1f;

    [AutoNetworkedField]
    public bool LockFacing;

    [AutoPausedField]
    public TimeSpan StartedAt;

    /// <summary>
    /// The current sprite motion, replicated with the timeline for clients entering PVS.
    /// </summary>
    [AutoNetworkedField]
    public Vector2 MotionOffset;

    [AutoNetworkedField, AutoPausedField]
    public TimeSpan MotionStartedAt;

    [AutoNetworkedField]
    public TimeSpan MotionDuration;

    public EntityUid Action;
    public EntityUid Provider;
    public bool RequireOwned;
    public bool Performed;
    public MapId Map;
    public RequestPerformActionEvent? Request;
    public EntityUid? CastRune;
    public int NextFrame;

    //SS220-dragon-breath begin
    /// <summary>Optional server-authoritative facing direction supplied by a performed channeled action.</summary>
    public Vector2? FacingDirectionOverride;
    //SS220-dragon-breath end
}
