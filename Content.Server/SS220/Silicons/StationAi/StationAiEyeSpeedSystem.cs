// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SS220.Silicons.StationAi;

namespace Content.Server.SS220.Silicons.StationAi;

public sealed partial class StationAiEyeSpeedSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiEyeSpeedComponent, BoundUserInterfaceMessageAttempt>(OnUiOpenAttempt);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeAttachedEvent>(OnEyeAttached);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeDetachedEvent>(OnEyeDetached);

        Subs.BuiEvents<StationAiEyeSpeedComponent>(StationAiEyeSpeedUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<StationAiSetEyeSpeedMessage>(OnSetSpeed);
        });
    }

    private void OnUiOpenAttempt(Entity<StationAiEyeSpeedComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is StationAiEyeSpeedUiKey.Key && args.Message is OpenBoundInterfaceMessage &&
            (args.Actor != ent.Owner || !TryGetEyeMovement(ent, out _)))
        {
            args.Cancel();
        }
    }

    private void OnUiOpened(Entity<StationAiEyeSpeedComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (TryGetEyeMovement(ent, out var eye))
            UpdateUi(ent, eye);
    }

    private void OnSetSpeed(Entity<StationAiEyeSpeedComponent> ent, ref StationAiSetEyeSpeedMessage args)
    {
        if (args.Actor != ent.Owner || !SharedStationAiSystem.IsValidEyeSpeed(args.Speed) ||
            !TryGetEyeMovement(ent, out var eye))
            return;

        var speed = MathF.Round(args.Speed, StationAiEyeSpeedComponent.SpeedDecimals);
        ent.Comp.Speed = speed;
        ApplySpeed(eye, speed);
        UpdateUi(ent, eye, args.RequestId);
    }

    private void UpdateUi(EntityUid ai, Entity<MovementSpeedModifierComponent> eye, uint requestId = 0)
    {
        float? standardSpeed = null;
        if (Prototype(eye.Owner)?.TryGetComponent<MovementSpeedModifierComponent>(out var prototypeMovement, EntityManager.ComponentFactory) == true &&
            SharedStationAiSystem.IsValidEyeSpeed(prototypeMovement.BaseSprintSpeed))
        {
            standardSpeed = prototypeMovement.BaseSprintSpeed;
        }

        var state = new StationAiEyeSpeedState(eye.Comp.BaseSprintSpeed, standardSpeed, requestId);
        _ui.SetUiState(ai, StationAiEyeSpeedUiKey.Key, state);
    }

    private void OnEyeAttached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeAttachedEvent args)
    {
        if (ent.Comp.Speed is { } speed && TryGetEyeMovement(ent, out var eye))
            ApplySpeed(eye, speed);
    }

    private void OnEyeDetached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeDetachedEvent args)
    {
        _ui.CloseUi(ent.Owner, StationAiEyeSpeedUiKey.Key);
    }

    private bool TryGetEyeMovement(EntityUid ai, out Entity<MovementSpeedModifierComponent> eye)
    {
        eye = default;
        if (!_stationAi.TryGetRemoteEye(ai, out var uid) ||
            !TryComp<MovementSpeedModifierComponent>(uid, out var movement) ||
            movement.BaseSprintSpeed <= 0f)
        {
            return false;
        }

        eye = (uid.Value, movement);
        return true;
    }

    private void ApplySpeed(Entity<MovementSpeedModifierComponent> eye, float speed)
    {
        if (eye.Comp.BaseSprintSpeed == speed)
            return;

        var walkSpeed = eye.Comp.BaseWalkSpeed / eye.Comp.BaseSprintSpeed * speed;
        _movementSpeed.ChangeBaseSpeed(eye, walkSpeed, speed, eye.Comp.Acceleration, eye.Comp);
    }
}
