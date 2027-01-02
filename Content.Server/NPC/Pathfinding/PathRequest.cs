using System.Threading;
using System.Threading.Tasks;
using Content.Shared.NPC;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.NPC.Pathfinding;

/// <summary>
/// Stores the in-progress data of a pathfinding request.
/// </summary>
public abstract class PathRequest
{
    public EntityCoordinates Start;

    public Task<PathResult> Task => Tcs.Task;
    public readonly TaskCompletionSource<PathResult> Tcs;

    public List<PathPoly> Polys = new();

    public bool Started = false;

    #region Pathfinding state

    public readonly Stopwatch Stopwatch = new();
    public PriorityQueue<ValueTuple<float, PathPoly>> Frontier = default!;
    public readonly Dictionary<PathPoly, float> CostSoFar = new();
    public readonly Dictionary<PathPoly, PathPoly> CameFrom = new();

    #endregion

    #region Data

    public readonly PathFlags Flags;
    public readonly int CollisionLayer;
    public readonly int CollisionMask;

    //SS220-FollowSpidersFix-Begin
    /// <summary>
    /// Collision passages that the pathfinding entity is allowed to walk through.
    /// </summary>
    public readonly HashSet<EntityUid>? PassableCollisionPassages;
    //SS220-FollowSpidersFix-End

    #endregion

    //SS220-FollowSpidersFix-Begin
    //public PathRequest(EntityCoordinates start, PathFlags flags, int layer, int mask, CancellationToken cancelToken)
    public PathRequest(EntityCoordinates start, PathFlags flags, int layer, int mask, HashSet<EntityUid>? passablePassages, CancellationToken cancelToken)
    //SS220-FollowSpidersFix-End
    {
        Start = start;
        Flags = flags;
        CollisionLayer = layer;
        CollisionMask = mask;
        PassableCollisionPassages = passablePassages; //SS220-FollowSpidersFix
        Tcs = new TaskCompletionSource<PathResult>(cancelToken);
    }

    //SS220-FollowSpidersFix-Begin
    public bool CanPassCollisionPassage(PathPoly poly)
    {
        return PassableCollisionPassages != null &&
               poly.CollisionPassages != null &&
               poly.CollisionPassages.Overlaps(PassableCollisionPassages);
    }
    //SS220-FollowSpidersFix-End
}

public sealed class AStarPathRequest : PathRequest
{
    public EntityCoordinates End;

    /// <summary>
    /// How close we need to be to the end node to be considered as arrived.
    /// </summary>
    public float Distance;

    public AStarPathRequest(
        EntityCoordinates start,
        EntityCoordinates end,
        PathFlags flags,
        float distance,
        int layer,
        int mask,
        //SS220-FollowSpidersFix-Begin
        // CancellationToken cancelToken) : base(start, flags, layer, mask, cancelToken)
        HashSet<EntityUid>? passablePassages,
        CancellationToken cancelToken) : base(start, flags, layer, mask, passablePassages, cancelToken)
        //SS220-FollowSpidersFix-End
    {
        Distance = distance;
        End = end;
    }
}

public sealed class BFSPathRequest : PathRequest
{
    /// <summary>
    /// How far away we're allowed to expand in distance.
    /// </summary>
    public float ExpansionRange;

    /// <summary>
    /// How many nodes we're allowed to expand
    /// </summary>
    public int ExpansionLimit;

    public BFSPathRequest(
        float expansionRange,
        int expansionLimit,
        EntityCoordinates start,
        PathFlags flags,
        int layer,
        int mask,
        //SS220-FollowSpidersFix-Begin
        // CancellationToken cancelToken) : base(start, flags, layer, mask, cancelToken)
        HashSet<EntityUid>? passablePassages,
        CancellationToken cancelToken) : base(start, flags, layer, mask, passablePassages, cancelToken)
        //SS220-FollowSpidersFix-End
        {
            ExpansionRange = expansionRange;
            ExpansionLimit = expansionLimit;
        }
}

/// <summary>
/// Stores the final result of a pathfinding request
/// </summary>
public sealed class PathResultEvent
{
    public PathResult Result;
    public readonly List<PathPoly> Path;

    public PathResultEvent(PathResult result, List<PathPoly> path)
    {
        Result = result;
        Path = path;
    }
}
