// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Roles;
using Content.Shared.SS220.Discord;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Shlepovend;

public abstract partial class SharedShlepovendSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;

    public ShlepaRewardGroupPrototype? GetHighestTier(SponsorTier[] tiers)
    {
        // Get highest player's tier
        var highestAvailableTierVal = 0;
        SponsorTier? highestAvailableTier = null;
        foreach (var tier in tiers)
        {
            if ((int) tier > highestAvailableTierVal)
            {
                highestAvailableTierVal = (int) tier;
                highestAvailableTier = tier;
            }
        }

        if (highestAvailableTier == null)
            return null;
        return GetTierRewardOrDefault(highestAvailableTier.Value);
    }

    public ShlepaRewardGroupPrototype? GetTierRewardOrDefault(SponsorTier tier)
    {
        if (!_prototype.TryGetInstances<ShlepaRewardGroupPrototype>(out var protos))
            return null;

        // Try to get a role proto with a corresponding enum
        foreach (var (_, proto) in protos)
        {
            if (proto.RequiredRole == tier)
                return proto;
        }

        return null;
    }

    /// <summary>
    /// Checks whether any of the player's sponsor tiers satisfies the group's role requirement.
    /// Groups without a required role are inaccessible.
    /// </summary>
    public static bool HasRequiredTier(ShlepaRewardGroupPrototype group, SponsorTier[] tiers)
    {
        if (group.RequiredRole is not { } role)
            return false;

        foreach (var tier in tiers)
        {
            if (group.IsExactRoleRequired ? tier == role : tier >= role)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether the player's job meets the reward's job restriction, if one is configured.
    /// </summary>
    public static bool IsJobAllowed(ShlepaRewardGroupPrototype group, EntProtoId item, ProtoId<JobPrototype>? job)
    {
        return !group.RequiredJobs.TryGetValue(item, out var jobs)
            || job is { } id && jobs.Contains(id);
    }
}

[Serializable, NetSerializable]
public sealed class ShlepovendStateMsg : EntityEventArgs
{
    public int Tokens;
    public ProtoId<JobPrototype>? Job;
}

[Serializable, NetSerializable]
public sealed class ShlepovendPurchaseMsg : BoundUserInterfaceMessage
{
    public ProtoId<ShlepaRewardGroupPrototype> GroupId;
    public EntProtoId ItemId;
}
