// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.
using Content.Shared.Camera;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.SS220.ToggleableEyeOffset;

namespace Content.Server.SS220.ToggleableEyeOffset.Systems;

public sealed partial class ToggleableEyeOffsetSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _eye = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ToggleableEyeOffsetComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ToggleableEyeOffsetComponent, GetEyePvsScaleEvent>(OnGetPvsScale);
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

    private void UpdatePvsScale(EntityUid uid)
    {
        if (!TryComp<ContentEyeComponent>(uid, out var contentEye))
            return;

        if (TryComp<EyeComponent>(uid, out var eye))
            _eye.UpdatePvsScale(uid, contentEye, eye);
    }

    private void OnGetPvsScale(Entity<ToggleableEyeOffsetComponent> ent, ref GetEyePvsScaleEvent args)
    {
        if (ent.Comp.Online && ent.Comp.LifeStage is ComponentLifeStage.Starting or ComponentLifeStage.Running)
            args.Scale += ent.Comp.PvsIncrease;
    }
}
