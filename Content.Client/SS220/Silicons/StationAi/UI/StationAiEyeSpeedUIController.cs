// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Client.UserInterface.Systems.Gameplay;
using Content.Shared.Movement.Components;
using Content.Client.Silicons.StationAi;
using Content.Shared.SS220.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Silicons.StationAi.UI;

public sealed partial class StationAiEyeSpeedUIController : UIController
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [UISystemDependency] private readonly StationAiSystem _ai = default!;
    [UISystemDependency] private readonly TransformSystem _transform = default!;
    [UISystemDependency] private readonly SpriteSystem _sprites = default!;

    private EntityQuery<StationAiEyeSpeedComponent> _settingsQuery;
    private EntityQuery<MovementSpeedModifierComponent> _movementQuery;
    private EntityQuery<SpriteComponent> _spriteQuery;

    private LayoutContainer? _viewport;
    private StationAiEyeSpeedHud? _hud;
    private EntityUid? _eye;

    public override void Initialize()
    {
        base.Initialize();
        var gameplay = UIManager.GetUIController<GameplayStateLoadController>();
        gameplay.OnScreenLoad += OnScreenLoad;
        gameplay.OnScreenUnload += OnScreenUnload;
    }

    private void OnScreenLoad()
    {
        _settingsQuery = EntityManager.GetEntityQuery<StationAiEyeSpeedComponent>();
        _movementQuery = EntityManager.GetEntityQuery<MovementSpeedModifierComponent>();
        _spriteQuery = EntityManager.GetEntityQuery<SpriteComponent>();
        _viewport = UIManager.ActiveScreen?.FindControl<LayoutContainer>("ViewportContainer");
    }

    private void OnScreenUnload()
    {
        RemoveHud();
        _viewport = null;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_viewport == null)
            return;

        if (_players.LocalEntity is not { } brain ||
            !_settingsQuery.TryComp(brain, out var settings) ||
            !_ai.TryGetRemoteEye(brain, out var eye) ||
            !_movementQuery.TryComp(eye, out var movement) ||
            !_spriteQuery.TryComp(eye, out var sprite))
        {
            RemoveHud();
            return;
        }

        if (_eye != eye || _hud == null)
        {
            RemoveHud();
            var prototype = EntityManager.GetComponent<MetaDataComponent>(eye.Value).EntityPrototype;
            if (prototype == null ||
                !prototype.TryGetComponent<MovementSpeedModifierComponent>(out var defaults, EntityManager.ComponentFactory))
                return;

            _eye = eye;
            _hud = new StationAiEyeSpeedHud();
            _hud.Configure(settings, defaults.BaseSprintSpeed);
            _hud.SpeedSelected += OnSpeedSelected;
            _viewport.AddChild(_hud);
        }

        _hud.SetSpeed(movement.BaseSprintSpeed);

        var matrix = _eyes.MainViewport.GetWorldToScreenMatrix();
        var center = Vector2.Transform(_transform.GetWorldPosition(eye.Value), matrix);
        var bounds = _sprites.GetLocalBounds((eye.Value, sprite));
        var width = Vector2.TransformNormal(Vector2.UnitX * bounds.Width, matrix).Length() / _viewport.UIScale;
        var height = Vector2.TransformNormal(Vector2.UnitY * bounds.Height, matrix).Length() / _viewport.UIScale;
        var origin = (center - _viewport.GlobalPixelPosition) / _viewport.UIScale;
        _hud.SetEyeBounds(origin, width, height);
    }

    private void OnSpeedSelected(float speed)
    {
        if (_eye is not { } eye ||
            !_movementQuery.TryComp(eye, out var movement) ||
            movement.BaseSprintSpeed == speed)
            return;

        EntityManager.RaisePredictiveEvent(new SetStationAiEyeSpeedEvent(speed));
    }

    private void RemoveHud()
    {
        if (_hud == null)
            return;

        _hud.SpeedSelected -= OnSpeedSelected;
        _hud.Orphan();
        _hud = null;
        _eye = null;
    }
}
