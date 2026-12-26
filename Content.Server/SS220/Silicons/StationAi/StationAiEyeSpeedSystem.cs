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

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeAttachedEvent>(OnEyeAttached);
    }

    public bool TrySetSpeed(EntityUid ai, float speed)
    {
        if (!SharedStationAiSystem.IsValidEyeSpeed(speed) ||
            !TryComp<StationAiEyeSpeedComponent>(ai, out var component) ||
            !TryGetEyeMovement(ai, out var eye))
            return false;

        speed = MathF.Round(speed, StationAiEyeSpeedComponent.SpeedDecimals);
        component.Speed = speed;
        ApplySpeed(eye, speed);
        return true;
    }

    private void OnEyeAttached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeAttachedEvent args)
    {
        if (ent.Comp.Speed is { } speed)
            TrySetSpeed(ent.Owner, speed);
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
