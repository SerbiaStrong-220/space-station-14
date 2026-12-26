// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Nutrition.Components;
using Content.Shared.SS220.Mood.Events;

namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class HungerSystem
{
    /// <summary>
    /// Snapshots nutrition at the old rate before gathering HungerGetDecayMultiplierEvent modifiers.
    /// This prevents applying the new decay rate retroactively.
    /// </summary>
    public void RefreshMoodDecayRate(Entity<HungerComponent?> ent)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return;

        SetAuthoritativeHungerValue((ent.Owner, ent.Comp), GetHunger(ent.Comp));
        var ev = new HungerGetDecayMultiplierEvent(1f);
        RaiseLocalEvent(ent, ref ev);
        var thresholdMultiplier = ent.Comp.HungerThresholdDecayModifiers.GetValueOrDefault(ent.Comp.CurrentThreshold, 1f);
        ent.Comp.ActualDecayRate = ent.Comp.BaseDecayRate * thresholdMultiplier * Math.Max(0f, ev.Multiplier);
        DirtyField(ent.Owner, ent.Comp, nameof(HungerComponent.ActualDecayRate));
    }
}
