// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Emag.Systems;
using Content.Shared.SS220.Silicons.Bots;

namespace Content.Server.SS220.Silicons.Bots;

public sealed class MedibotModeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MedibotModeComponent, MedibotModeChangedEvent>(OnModeChanged);
        SubscribeLocalEvent<MedibotModeComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    private void OnModeChanged(EntityUid uid, MedibotModeComponent comp, MedibotModeChangedEvent args)
    {
        if (!TryComp<HTNComponent>(uid, out var htn))
            return;

        var radius = comp.Radii.GetValueOrDefault(comp.Mode, 0f);
        htn.Blackboard.SetValue(NPCBlackboard.MedibotInjectRange, radius);
    }

    private void OnGotEmagged(EntityUid uid, MedibotModeComponent comp, ref GotEmaggedEvent args)
    {
        if (comp.Mode == MedibotMode.Large)
            return;

        comp.Mode = MedibotMode.Large;
        Dirty(uid, comp);
        RaiseLocalEvent(uid, new MedibotModeChangedEvent(uid, comp));
    }
}
