// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Components;
using Content.Shared.SS220.LiquidSplatters;
using Content.Shared.Standing;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server.SS220.LiquidSplatters;


public sealed partial class LiquidSplattersSystem
{
    [Dependency] private readonly ReactiveSystem _reactive = default!;
    [Dependency] private readonly SharedGravitySystem _gravity = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;

    private void InitializePuddles()
    {
        SubscribeLocalEvent<PuddleComponent, StartCollideEvent>(OnPuddleCollide);
    }

    private void OnPuddleCollide(Entity<PuddleComponent> puddle, ref StartCollideEvent args)
    {
        var walker = args.OtherEntity;

        // Same filter as StepTrigger: once per mob (its hard fixture), nobody flying over the puddle
        if (!args.OtherFixture.Hard || !HasComp<MobStateComponent>(walker))
            return;

        if (args.OtherBody.BodyStatus == BodyStatus.InAir || _gravity.IsWeightless(walker))
            return;

        if (!_solution.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var puddleSolution)
            || puddleSolution.Volume <= 0)
            return;

        var settings = _proto.Index(DefaultSettings);
        var lying = _standing.IsDown(walker);

        var amount = FixedPoint2.Clamp(puddleSolution.Volume * settings.PuddleStepFraction,
            settings.PuddleStepMinAmount,
            settings.PuddleStepMaxAmount);
        if (lying)
            amount *= settings.PuddleCrawlMultiplier;

        amount = FixedPoint2.Min(amount, puddleSolution.Volume);
        if (amount <= 0)
            return;

        var slots = lying ? settings.PuddleCrawlSlots : settings.PuddleWalkSlots;
        var wornCount = CountWornItems(walker, slots);
        if (wornCount == 0)
        {
            // Bare feet or bare body. Non-reactive mobs (borgs) would just eat the liquid, so they are skipped
            if (!HasComp<ReactiveComponent>(walker))
                return;

            var touched = _solution.SplitSolution(puddle.Comp.Solution.Value, amount);
            _reactive.DoEntityReaction(walker, touched, ReactionMethod.Touch);
            return;
        }

        // Every worn item of the list touches the floor, they share the taken amount
        var share = amount / wornCount;
        foreach (var slot in slots)
        {
            if (_inventorySystem.TryGetSlotEntity(walker, slot, out var item))
                TransferPuddleToItem(puddle.Comp.Solution.Value, share, item.Value, settings);
        }
    }

    private int CountWornItems(EntityUid walker, List<string> slots)
    {
        var count = 0;
        foreach (var slot in slots)
        {
            if (_inventorySystem.TryGetSlotEntity(walker, slot, out _))
                count++;
        }

        return count;
    }

    private void TransferPuddleToItem(Entity<SolutionComponent> puddleSolution,
        FixedPoint2 amount,
        EntityUid item,
        LiquidSplattersSettingsPrototype settings)
    {
        var portion = _solution.SplitSolution(puddleSolution, amount);
        var returned = new Solution();

        // Washing first frees space for what the rest of the portion brings
        var washedOff = WashSplatters(item, portion, returned);

        // The portion's own cleaning reagents wash off only amount × effectiveness (a quarter of it for water),
        // the limit is for the splatters washed off, so the rest of the needed reagents comes from the puddle
        if (washedOff < amount && TryGetSplatterSolution(item, out _))
        {
            var cleaner = TakeCleaningReagents(puddleSolution, amount - washedOff, settings);
            WashSplatters(item, cleaner, returned);
            returned.AddSolution(cleaner, _proto);
        }

        // Backwards: RemoveReagent swaps the last reagent into the removed slot, and that one is already checked
        for (var i = portion.Contents.Count - 1; i >= 0; i--)
        {
            var reagent = portion.Contents[i];
            if (!settings.CleaningReagentsEffectiveness.ContainsKey(reagent.Reagent.Prototype))
                continue;

            portion.RemoveReagent(reagent);
            returned.AddReagent(reagent);
        }

        if (portion.Volume > 0)
        {
            var added = AddSplatter(item, portion);
            portion.SplitSolution(added);
            returned.AddSolution(portion, _proto);
        }

        if (returned.Volume > 0)
            _solution.AddSolution(puddleSolution, returned);
    }

    private Solution TakeCleaningReagents(Entity<SolutionComponent> puddleSolution,
        FixedPoint2 washAmount,
        LiquidSplattersSettingsPrototype settings)
    {
        var cleaner = new Solution();
        var contents = puddleSolution.Comp.Solution.Contents;

        // Backwards: removing a reagent fully swaps the last one into its slot
        for (var i = contents.Count - 1; i >= 0 && washAmount > 0; i--)
        {
            var reagent = contents[i];
            if (!settings.CleaningReagentsEffectiveness.TryGetValue(reagent.Reagent.Prototype, out var effectiveness)
                || effectiveness <= 0)
                continue;

            var take = FixedPoint2.Min(reagent.Quantity, washAmount / effectiveness);
            var taken = _solution.RemoveReagent(puddleSolution, new ReagentQuantity(reagent.Reagent, take));
            if (taken <= 0)
                continue;

            cleaner.AddReagent(reagent.Reagent, taken);
            washAmount -= taken * effectiveness;
        }

        return cleaner;
    }
}
