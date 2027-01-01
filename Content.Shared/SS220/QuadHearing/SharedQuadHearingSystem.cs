using Content.Shared.Actions;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using System.Numerics;

namespace Content.Shared.SS220.QuadHearing;

public abstract partial class SharedQuadHearingSystem : EntitySystem
{
    [Dependency] private IMapManager _mapMng = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<QuadHearingComponent, ToggleQuadHearingEvent>(OnToggleAction);
    }

    protected virtual void OnToggleAction(Entity<QuadHearingComponent> ent, ref ToggleQuadHearingEvent args)
    {
        if (args.Handled)
            return;

        ent.Comp.ShowEffect = !ent.Comp.ShowEffect;
        Dirty(ent);

        args.Toggle = true;
        args.Handled = true;
    }

    public void RegisterTarget(ProtoId<QuadHearingTargetPrototype> protoId, EntityUid target)
    {
        RegisterTarget(protoId, new EntityCoordinates(target, Vector2.Zero));
    }

    public void RegisterTarget(ProtoId<QuadHearingTargetPrototype> protoId, MapCoordinates coords)
    {
        if (_map.TryGetMap(coords.MapId, out var map))
            RegisterTarget(protoId, new EntityCoordinates(map.Value, coords.Position));
    }

    // Only the server determines which listeners receive a marker and its approximate position.
    public virtual void RegisterTarget(ProtoId<QuadHearingTargetPrototype> protoId, EntityCoordinates coords)
    {
    }

    protected EntityCoordinates ToMapOrGridCoordinates(EntityCoordinates coords)
    {
        var mapCoords = _transform.ToMapCoordinates(coords);
        if (_mapMng.TryFindGridAt(mapCoords, out var gridUid, out _) && !TerminatingOrDeleted(gridUid))
            return gridUid == coords.EntityId ? coords : _transform.ToCoordinates(gridUid, mapCoords);

        if (_map.TryGetMap(mapCoords.MapId, out var mapUid))
            return new EntityCoordinates(mapUid.Value, mapCoords.Position);

        return coords;
    }

    protected bool CanRegisterTarget(Entity<QuadHearingComponent> recipient, MapCoordinates targetMapCoords, float range, out float distanceSquared)
    {
        distanceSquared = 0f;
        var recipientMapCoords = _transform.GetMapCoordinates(recipient.Owner);

        if (recipientMapCoords.MapId != targetMapCoords.MapId)
            return false;

        var delta = recipientMapCoords.Position - targetMapCoords.Position;
        distanceSquared = delta.LengthSquared();
        if (distanceSquared < recipient.Comp.MinDistance * recipient.Comp.MinDistance || distanceSquared > range * range)
            return false;

        return true;
    }

    protected static float GetHearingRange(QuadHearingTargetPrototype proto, Entity<QuadHearingComponent> recipient)
    {
        if (recipient.Comp.HearingRangeOverride is { } ovr && ovr.TryGetValue(proto.ID, out var ovrRange))
            return ovrRange;

        return proto.HearingRange;
    }
}

[Serializable, NetSerializable]
public sealed class QuadHearingRegisterTargetMessage : EntityEventArgs
{
    public required ProtoId<QuadHearingTargetPrototype> ProtoId;
    public required NetCoordinates Coordinates;
}

[DataDefinition]
public sealed partial class ToggleQuadHearingEvent : InstantActionEvent { }
