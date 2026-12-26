// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Body;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private static readonly ProtoId<OrganCategoryPrototype> TorsoCategory = "Torso";

    /// <summary>
    /// Gives every organ of the target the skin profile of the source torso before the organs copy their look,
    /// so a part the source lacks or has a prosthesis in still matches the rest of the body.
    /// </summary>
    private void CopyBodyProfile(Container sourceOrgans, EntityUid target)
    {
        foreach (var sourceOrgan in sourceOrgans.ContainedEntities)
        {
            if (!TryComp<OrganComponent>(sourceOrgan, out var organ)
                || organ.Category != TorsoCategory
                || !TryComp<VisualOrganComponent>(sourceOrgan, out var visual))
                continue;

            ApplyProfile(target, visual.Profile);
            return;
        }
    }

    /// <summary>
    /// A prosthesis and a living part don't look alike, so neither copies the look of the other.
    /// </summary>
    private bool IsProsthesisMismatch(EntityUid source, EntityUid target)
    {
        return HasComp<ProsthesisComponent>(source) != HasComp<ProsthesisComponent>(target);
    }
}
