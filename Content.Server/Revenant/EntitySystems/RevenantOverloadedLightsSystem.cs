using Content.Server.Beam;
using Content.Shared.Interaction;
using Content.Shared.Revenant.Components;
using Content.Shared.Revenant.EntitySystems;
using Robust.Server.GameObjects;

namespace Content.Server.Revenant.EntitySystems;

/// <summary>
/// This handles...
/// </summary>
public sealed class RevenantOverloadedLightsSystem : SharedRevenantOverloadedLightsSystem
{
    [Dependency] private readonly BeamSystem _beam = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!; //SS220-revenant-update

    protected override void OnZap(Entity<RevenantOverloadedLightsComponent> lights)
    {
        var component = lights.Comp;
        //SS220-revenant-update begin
        if (component.Target == null || TerminatingOrDeleted(component.Target.Value) ||
            !TryComp<PointLightComponent>(lights, out var point) || !point.Enabled)
        //SS220-revenant-update end
            return;

        var lxform = Transform(lights);
        var txform = Transform(component.Target.Value);

        if (!lxform.Coordinates.TryDistance(EntityManager, txform.Coordinates, out var distance))
            return;
        if (distance > component.ZapRange || !_interaction.InRangeUnobstructed(lights.Owner, component.Target.Value, component.ZapRange)) //SS220-revenant-update
            return;

        _beam.TryCreateBeam(lights, component.Target.Value, component.ZapBeamEntityId);
    }
}
