// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Silicons.StationAi;

[Serializable, NetSerializable]
public sealed class SetStationAiEyeSpeedEvent(float speed) : EntityEventArgs
{
    public float Speed { get; } = speed;
}

public sealed partial class StationAiEyeSpeedSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<SetStationAiEyeSpeedEvent>(OnSetSpeed);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeAttachedEvent>(OnEyeAttached);
    }

    private void OnSetSpeed(SetStationAiEyeSpeedEvent message, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } ai &&
            _blocker.CanComplexInteract(ai) &&
            TryComp<StationAiEyeSpeedComponent>(ai, out var component))
            SetSpeed((ai, component), message.Speed);
    }

    private void SetSpeed(Entity<StationAiEyeSpeedComponent> ai, float speed)
    {
        if (!float.IsFinite(speed) || speed < ai.Comp.MinSpeed || speed > ai.Comp.MaxSpeed ||
            !TryGetEyeMovement(ai, out var eye))
            return;

        speed = Math.Clamp(MathF.Round(speed), ai.Comp.MinSpeed, ai.Comp.MaxSpeed);
        if (ai.Comp.Speed != speed)
        {
            ai.Comp.Speed = speed;
            Dirty(ai);
        }
        ApplySpeed(eye, speed);
    }

    private void OnEyeAttached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeAttachedEvent args)
    {
        if (ent.Comp.Speed is { } speed)
            SetSpeed(ent, speed);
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
