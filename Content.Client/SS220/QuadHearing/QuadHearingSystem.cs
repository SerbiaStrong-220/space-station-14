using Content.Shared.SS220.QuadHearing;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Analyzers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.QuadHearing;

public sealed partial class QuadHearingSystem : SharedQuadHearingSystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IPlayerManager _player = default!;

    private QuadHearingOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new();
        _overlayManager.AddOverlay(_overlay);

        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _overlay?.ClearTargets());
        SubscribeLocalEvent<QuadHearingComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeNetworkEvent<QuadHearingRegisterTargetMessage>(OnRegisterTargetMessage);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay != null)
        {
            _overlayManager.RemoveOverlay(_overlay);
            _overlay.Dispose();
            _overlay = null;
        }
    }

    protected override void OnToggleAction(Entity<QuadHearingComponent> ent, ref ToggleQuadHearingEvent args)
    {
        base.OnToggleAction(ent, ref args);
        ClearIfDisabled(ent);
    }

    private void OnHandleState(Entity<QuadHearingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ClearIfDisabled(ent);
    }

    private void ClearIfDisabled(Entity<QuadHearingComponent> ent)
    {
        if (ent.Owner == _player.LocalEntity && !ent.Comp.ShowEffect)
            _overlay?.ClearTargets();
    }

    private void OnRegisterTargetMessage(QuadHearingRegisterTargetMessage msg)
    {
        if (_player.LocalEntity is not { } player ||
            !TryComp<QuadHearingComponent>(player, out var hearing) ||
            !hearing.ShowEffect)
            return;

        var coords = GetCoordinates(msg.Coordinates);
        if (Exists(coords.EntityId))
            _overlay?.RegisterTarget(_prototype.Index(msg.ProtoId), coords);
    }
}
