// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SS220.Silicons.StationAi;
using Content.Shared.Verbs;

namespace Content.Server.SS220.Silicons.StationAi;

public sealed partial class StationAiEyeSpeedSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiEyeSpeedComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, BoundUserInterfaceMessageAttempt>(OnUiOpenAttempt);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeAttachedEvent>(OnEyeAttached);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeDetachedEvent>(OnEyeDetached);

        Subs.BuiEvents<StationAiEyeSpeedComponent>(StationAiEyeSpeedUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<StationAiSetEyeSpeedMessage>(OnSetSpeed);
        });
    }

    private void OnGetVerbs(Entity<StationAiEyeSpeedComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanComplexInteract || !TryGetEyeMovement(ent, out var eye) || args.Target != eye.Owner)
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("station-ai-eye-speed-title"),
            Act = () => _ui.TryOpenUi(ent.Owner, StationAiEyeSpeedUiKey.Key, ent.Owner),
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
        if (TryApplySpeed(eye, speed))
            UpdateUi(ent, eye);
    }

    private void UpdateUi(EntityUid ai, Entity<MovementSpeedModifierComponent> eye)
    {
        float? standardSpeed = null;
        if (Prototype(eye.Owner)?.TryGetComponent<MovementSpeedModifierComponent>(out var prototypeMovement, EntityManager.ComponentFactory) == true &&
            SharedStationAiSystem.IsValidEyeSpeed(prototypeMovement.BaseSprintSpeed))
        {
            standardSpeed = prototypeMovement.BaseSprintSpeed;
        }

        _ui.SetUiState(ai, StationAiEyeSpeedUiKey.Key, new StationAiEyeSpeedState(eye.Comp.BaseSprintSpeed, standardSpeed));
    }

    private void OnEyeAttached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeAttachedEvent args)
    {
        if (ent.Comp.Speed is { } speed && TryGetEyeMovement(ent, out var eye))
            TryApplySpeed(eye, speed);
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

    private bool TryApplySpeed(Entity<MovementSpeedModifierComponent> eye, float speed)
    {
        if (eye.Comp.BaseSprintSpeed == speed)
            return false;

        var walkSpeed = eye.Comp.BaseWalkSpeed / eye.Comp.BaseSprintSpeed * speed;
        _movementSpeed.ChangeBaseSpeed(eye, walkSpeed, speed, eye.Comp.Acceleration, eye.Comp);
        return true;
    }
}
