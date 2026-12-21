// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Construction;
using Content.Shared.Examine;
using Content.Shared.SS220.Power;

namespace Content.Server.SS220.Power.Construction;

/// <summary>
/// Requires a power controller's repair cover to be open before deconstruction.
/// Machines without this cover are unaffected by this condition in the common machine graph.
/// </summary>
[DataDefinition]
public sealed partial class PowerRepairPanel : IGraphCondition
{
    public bool Condition(EntityUid uid, IEntityManager entityManager)
    {
        return !entityManager.TryGetComponent<PowerRepairPanelComponent>(uid, out var panel) || panel.Open;
    }

    public bool DoExamine(ExaminedEvent args)
    {
        var entityManager = IoCManager.Resolve<IEntityManager>();
        if (!entityManager.TryGetComponent<PowerRepairPanelComponent>(args.Examined, out var panel) || panel.Open)
            return false;

        args.PushMarkup(Loc.GetString("power-malfunction-open-panel"));
        return true;
    }

    public IEnumerable<ConstructionGuideEntry> GenerateGuideEntry()
    {
        yield return new ConstructionGuideEntry { Localization = "power-repair-panel-construction-open" };
    }
}
