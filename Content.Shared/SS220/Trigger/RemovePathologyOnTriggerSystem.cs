// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.SS220.Pathology;
using Content.Shared.Trigger;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Trigger;

public sealed partial class RemovePathologyOnTriggerSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedPathologySystem _pathology = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RemovePathologyOnTriggerComponent, TriggerEvent>(OnTrigger);
    }

    private void OnTrigger(Entity<RemovePathologyOnTriggerComponent> ent, ref TriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        var nullableTarget = ent.Comp.TargetUser ? args.User : ent.Owner;

        if (nullableTarget is not { } target)
            return;

        foreach (var selector in ent.Comp.CurePathologyStacksSelectors)
        {
            foreach (var (id, deltaStack) in selector)
            {
                if (_pathology.TryChangePathologyStack(target, id, deltaStack))
                    break;
            }
        }

        HealByPriority(ent.Comp, target);
    }

    private void HealByPriority(RemovePathologyOnTriggerComponent comp, EntityUid target)
    {
        foreach (var id in comp.PriorityRegress)
        {
            if (IsOrganRotten(target, id))
                continue;

            if (_pathology.TryRegressPathology(target, id, comp.RegressStackCount, toLevel: 0))
                return;
        }

        foreach (var id in comp.PriorityRemove)
        {
            if (IsBelowMinLevel(comp, target, id))
                continue;

            if (_pathology.TryRemovePathology(target, id, checkStacks: false))
                return;
        }
    }

    private bool IsBelowMinLevel(RemovePathologyOnTriggerComponent comp, EntityUid target, ProtoId<PathologyPrototype> pathologyId)
    {
        return comp.PriorityRemoveMinLevels.TryGetValue(pathologyId, out var minLevel)
            && TryComp<PathologyHolderComponent>(target, out var holder)
            && holder.ActivePathologies.TryGetValue(pathologyId, out var data)
            && data.Level < minLevel;
    }

    private bool IsOrganRotten(EntityUid target, ProtoId<PathologyPrototype> pathologyId)
    {
        return _prototype.Resolve(pathologyId, out var pathology)
            && pathology.Organ is { } category
            && _body.TryGetOrganByCategory(target, category, out var organ)
            && HasComp<RottingComponent>(organ);
    }
}
