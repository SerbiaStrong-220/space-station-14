// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Traits;
using Content.Shared.Traits.Assorted;

namespace Content.Shared.SS220.Pathology;

/// <summary>
/// Poor vision and full blindness are the same component with different strength, so a blinding pathology can't give its trait
/// to an entity with poor vision. The sight is blocked by the pathology itself, the poor vision stays untouched and is back after the cure.
/// </summary>
public abstract partial class SharedPathologySystem
{
    [Dependency] private BlindableSystem _blindable = default!;

    private void InitializeBlindnessEvents()
    {
        SubscribeLocalEvent<PathologyHolderComponent, CanSeeAttemptEvent>(OnCanSeeAttempt);
    }

    private void OnCanSeeAttempt(Entity<PathologyHolderComponent> entity, ref CanSeeAttemptEvent args)
    {
        if (!args.Cancelled && HasBlindingPathology(entity.Comp))
            args.Cancel();
    }

    private bool HasBlindingPathology(PathologyHolderComponent holder)
    {
        foreach (var (pathologyId, data) in holder.ActivePathologies)
        {
            if (!_prototype.Resolve(pathologyId, out var pathologyPrototype))
                continue;

            var maxLevel = Math.Min(data.Level, pathologyPrototype.Definition.Length - 1);
            for (var i = 0; i <= maxLevel; i++)
            {
                if (_prototype.Resolve(pathologyPrototype.Definition[i].Trait, out var trait) && IsBlindingTrait(trait))
                    return true;
            }
        }

        return false;
    }

    private static bool IsBlindingTrait(TraitPrototype trait)
    {
        if (trait.Components is not { } components)
            return false;

        foreach (var entry in components.Values)
        {
            // zero is the full blindness, see PermanentBlindnessComponent
            if (entry.Component is PermanentBlindnessComponent { Blindness: 0 })
                return true;
        }

        return false;
    }
}
