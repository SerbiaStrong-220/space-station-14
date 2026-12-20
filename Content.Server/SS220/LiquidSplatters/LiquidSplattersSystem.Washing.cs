// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.SS220.LiquidSplatters;
using Robust.Shared.Map;

namespace Content.Server.SS220.LiquidSplatters;

public sealed partial class LiquidSplattersSystem
{
    private void InitializeWashing()
    {
        SubscribeLocalEvent<LiquidSplattersComponent, ReactionEntityEvent>(OnReaction);
        SubscribeLocalEvent<InventoryComponent, ReactionEntityEvent>(OnWearerReaction);
    }

    public FixedPoint2 WashSplatters(EntityUid target, Solution cleaner, Solution? drain)
    {
        if (!TryComp<LiquidSplattersComponent>(target, out var comp))
            return FixedPoint2.Zero;

        Entity<SolutionComponent>? splatters = null;
        if (!_solution.ResolveSolution(target, comp.ContainerName, ref splatters, out var splattersSolution))
            return FixedPoint2.Zero;

        var settings = _proto.Index(DefaultSettings);
        var washedOff = FixedPoint2.Zero;

        // Backwards: RemoveReagent swaps the last reagent into the slot of a fully removed one
        for (var i = cleaner.Contents.Count - 1; i >= 0 && splattersSolution.Volume > 0; i--)
        {
            var reagent = cleaner.Contents[i];
            if (!settings.CleaningReagentsEffectiveness.TryGetValue(reagent.Reagent.Prototype, out var effectiveness)
                || effectiveness <= 0)
                continue;

            var removed = _solution.SplitSolution(splatters.Value, reagent.Quantity * effectiveness);
            if (removed.Volume <= 0)
                continue;

            var used = FixedPoint2.Min(reagent.Quantity, removed.Volume / effectiveness);
            cleaner.RemoveReagent(new ReagentQuantity(reagent.Reagent, used));
            washedOff += removed.Volume;

            if (drain != null && settings.RinsingReagents.Contains(reagent.Reagent.Prototype))
                drain.AddSolution(removed, _proto);
        }

        return washedOff;
    }

    public FixedPoint2 CleanSplattersOnTile(TileRef tile, ReagentPrototype reagent, FixedPoint2 reactVolume)
    {
        if (!IsCleaningReagent(reagent.ID))
            return FixedPoint2.Zero;

        var cleaner = new Solution(reagent.ID, reactVolume);
        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(tile))
        {
            if (cleaner.Volume <= 0)
                break;

            WashSplatters(uid, cleaner, null);
        }

        return reactVolume - cleaner.Volume;
    }

    private void OnReaction(Entity<LiquidSplattersComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || !IsCleaningReagent(args.Reagent.ID))
            return;

        var cleaner = new Solution();
        cleaner.AddReagent(args.ReagentQuantity);
        WashSplatters(ent.Owner, cleaner, null);
    }

    private void OnWearerReaction(Entity<InventoryComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || !IsCleaningReagent(args.Reagent.ID))
            return;

        var stained = 0;
        var enumerator = _inventorySystem.GetSlotEnumerator((ent.Owner, ent.Comp));
        while (enumerator.NextItem(out var item))
        {
            if (TryGetSplatterSolution(item, out _))
                stained++;
        }

        if (stained == 0)
            return;

        var share = args.ReagentQuantity.Quantity / (float) stained;
        enumerator = _inventorySystem.GetSlotEnumerator((ent.Owner, ent.Comp));
        while (enumerator.NextItem(out var item))
        {
            if (!TryGetSplatterSolution(item, out _))
                continue;

            var cleaner = new Solution();
            cleaner.AddReagent(new ReagentQuantity(args.ReagentQuantity.Reagent, share));
            WashSplatters(item, cleaner, null);
        }
    }

    private bool IsCleaningReagent(string reagentId)
    {
        return _proto.Index(DefaultSettings).CleaningReagentsEffectiveness.TryGetValue(reagentId, out var effectiveness)
            && effectiveness > 0;
    }
}
