// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.TXT

using Content.Shared.Camera;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.SS220.ToggleableEyeOffset;

namespace Content.Server.SS220.ToggleableEyeOffset;

public sealed partial class ToggleableEyeOffsetSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _eye = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ToggleableEyeOffsetComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, GetEyePvsScaleEvent>(OnGetPvsScale);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, BlindnessChangedEvent>(OnBlindnessChanged);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnStartup(Entity<ToggleableEyeOffsetComponent> ent, ref ComponentStartup args)
    {
        UpdatePvsScale(ent);
    }

    private void OnShutdown(Entity<ToggleableEyeOffsetComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            UpdatePvsScale(ent);
    }

    private void OnBlindnessChanged(Entity<ToggleableEyeOffsetComponent> ent, ref BlindnessChangedEvent args)
    {
        UpdatePvsScale(ent);
    }

    private void OnMobStateChanged(Entity<ToggleableEyeOffsetComponent> ent, ref MobStateChangedEvent args)
    {
        UpdatePvsScale(ent);
    }

    private void UpdatePvsScale(EntityUid uid)
    {
        if (!TryComp<ContentEyeComponent>(uid, out var contentEye))
            return;

        if (TryComp<EyeComponent>(uid, out var eye))
            _eye.UpdatePvsScale(uid, contentEye, eye);
    }

    private void OnGetPvsScale(Entity<ToggleableEyeOffsetComponent> ent, ref GetEyePvsScaleEvent args)
    {
        if (!ent.Comp.Online || ent.Comp.LifeStage is not (ComponentLifeStage.Starting or ComponentLifeStage.Running))
            return;

        if (TryComp<MobStateComponent>(ent, out var mobState) && mobState.CurrentState != MobState.Alive)
            return;

        args.Scale += ent.Comp.PvsIncrease;
    }
}
