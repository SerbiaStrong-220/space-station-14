using Content.Server.Actions;
using Content.Shared.SS220.QuadHearing;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.QuadHearing;

public sealed partial class QuadHearingSystem : SharedQuadHearingSystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private ActionsSystem _actions = default!;

    private static readonly EntProtoId ActionId = "ActionToggleQuadHearing";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<QuadHearingComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<QuadHearingComponent, ComponentRemove>(OnRemove);
    }

    private void OnMapInit(Entity<QuadHearingComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ToggleActionEntity, ActionId);
        Dirty(ent);
    }

    private void OnRemove(Entity<QuadHearingComponent> ent, ref ComponentRemove args)
    {
        _actions.RemoveAction(ent.Comp.ToggleActionEntity);
        Dirty(ent);
    }

    /// <inheritdoc/>
    public override void RegisterTarget(ProtoId<QuadHearingTargetPrototype> protoId, EntityCoordinates coords)
    {
        coords = ToMapOrGridCoordinates(coords);
        var mapCoords = _transform.ToMapCoordinates(coords);
        var proto = _prototype.Index(protoId);

        var query = EntityQueryEnumerator<QuadHearingComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.ShowEffect || !_player.TryGetSessionByEntity(uid, out var session))
                continue;

            if (session.Status is not SessionStatus.InGame)
                continue;

            var range = GetHearingRange(proto, (uid, comp));
            if (!CanRegisterTarget((uid, comp), mapCoords, range, out var distanceSquared))
                continue;

            var radius = MathF.Sqrt(distanceSquared) * proto.RandomOffsetCoefficient;
            var offset = _random.NextAngle().ToVec() * _random.NextFloat(0, radius);
            var marker = new EntityCoordinates(coords.EntityId, coords.Position + offset);
            var msg = new QuadHearingRegisterTargetMessage
            {
                ProtoId = protoId,
                Coordinates = GetNetCoordinates(marker)
            };

            RaiseNetworkEvent(msg, session);
        }
    }
}
