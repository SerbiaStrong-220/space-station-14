using Content.Server.GameTicking;
using Content.Server.SS220.Hallucination;
using Content.Server.SS220.Revenant;
using Content.Shared.Eye;
using Content.Shared.Revenant.Components;
using Content.Shared.Revenant.EntitySystems;
using Robust.Server.GameObjects;

namespace Content.Server.Revenant.EntitySystems;

public sealed class CorporealSystem : SharedCorporealSystem
{
    [Dependency] private readonly HallucinationSystem _hallucination = default!;
    [Dependency] private readonly VisibilitySystem _visibilitySystem = default!;
    [Dependency] private readonly GameTicker _ticker = default!;

    //SS220-revenant-update begin
    [Dependency] private RevenantCounterplaySystem _counterplay = default!;
    //SS220-revenant-update end

    public override void OnStartup(EntityUid uid, CorporealComponent component, ComponentStartup args)
    {
        base.OnStartup(uid, component, args);

        if (TryComp<VisibilityComponent>(uid, out var visibility))
        {
            _visibilitySystem.RemoveLayer((uid, visibility), (int) VisibilityFlags.Ghost, false);
            _visibilitySystem.AddLayer((uid, visibility), (int) VisibilityFlags.Normal, false);
            _visibilitySystem.RefreshVisibility(uid, visibility);
        }

        //SS220-revenant-update begin
        if (HasComp<RevenantComponent>(uid))
            return;
        //SS220-revenant-update end

        //SS220-make-revenant-hallucinationSource-begin
        if (HasComp<HallucinationSourceComponent>(uid))
            _hallucination.SetHallucinationSourceActiveFlag(uid, true);
        //SS220-make-revenant-hallucinationSource-end
    }

    public override void OnShutdown(EntityUid uid, CorporealComponent component, ComponentShutdown args)
    {
        base.OnShutdown(uid, component, args);

        if (TryComp<VisibilityComponent>(uid, out var visibility) && _ticker.RunLevel != GameRunLevel.PostRound)
        {
            _visibilitySystem.AddLayer((uid, visibility), (int) VisibilityFlags.Ghost, false);
            _visibilitySystem.RemoveLayer((uid, visibility), (int) VisibilityFlags.Normal, false);
            _visibilitySystem.RefreshVisibility(uid, visibility);
        }

        _counterplay.ClearPassiveAura(uid); //SS220-revenant-update

        //SS220-make-revenant-hallucinationSource-begin
        if (HasComp<HallucinationSourceComponent>(uid))
            _hallucination.SetHallucinationSourceActiveFlag(uid, false);
        //SS220-make-revenant-hallucinationSource-end
    }
}
