// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.LiquidSplatters;

public abstract partial class SharedLiquidSplattersSystem : EntitySystem
{
    [Dependency] protected SharedSolutionContainerSystem _solution = default!;
    [Dependency] protected IPrototypeManager _proto = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    protected static readonly ProtoId<LiquidSplattersSettingsPrototype> DefaultSettings = "LiquidSplattersSettingsDefault";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LiquidSplattersComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<LiquidSplattersComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<LiquidSplattersComponent, SoakSplattersDoAfterEvent>(OnSoakDoAfter);
    }

    private void OnInteractUsing(Entity<LiquidSplattersComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<AbsorbentComponent>(args.Used, out var absorbent))
            return;

        if (GetSplatterVolume(ent) <= 0)
            return;

        args.Handled = true;

        var amount = GetSoakAmount(ent, (args.Used, absorbent));
        if (amount <= 0)
            return;

        var settings = _proto.Index(DefaultSettings);
        var seconds = amount.Float() * settings.AbsorbentSecondsPerUnit;

        var doAfter = new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(seconds),
            new SoakSplattersDoAfterEvent(), ent, target: ent, used: args.Used)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnSoakDoAfter(Entity<LiquidSplattersComponent> ent, ref SoakSplattersDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used
            || !TryComp<AbsorbentComponent>(used, out var absorbent))
            return;

        var amount = GetSoakAmount(ent, (used, absorbent));
        if (amount <= 0)
            return;

        if (!_solution.TryGetSolution(ent.Owner, ent.Comp.ContainerName, out var splatterSol, out _)
            || !_solution.TryGetSolution(used, absorbent.SolutionName, out var absorbentSol, out _))
            return;

        var soaked = _solution.SplitSolution(splatterSol.Value, amount);
        _solution.TryAddSolution(absorbentSol.Value, soaked);

        args.Handled = true;
    }

    private FixedPoint2 GetSoakAmount(Entity<LiquidSplattersComponent> target, Entity<AbsorbentComponent> absorbent)
    {
        if (!_solution.TryGetSolution(absorbent.Owner, absorbent.Comp.SolutionName, out _, out var absorbentSolution))
            return FixedPoint2.Zero;

        var capacity = FixedPoint2.Min(absorbent.Comp.PickupAmount, absorbentSolution.AvailableVolume);
        return FixedPoint2.Min(GetSplatterVolume(target), capacity);
    }

    private FixedPoint2 GetSplatterVolume(Entity<LiquidSplattersComponent> ent)
    {
        return _solution.TryGetSolution(ent.Owner, ent.Comp.ContainerName, out _, out var solution)
            ? solution.Volume
            : FixedPoint2.Zero;
    }

    private void OnExamined(Entity<LiquidSplattersComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (!_solution.TryGetSolution(ent.Owner, ent.Comp.ContainerName, out _, out var solution)
            || solution.Volume <= 0)
            return;

        if (solution.GetPrimaryReagentId() is not { } primaryId
            || !_proto.TryIndex<ReagentPrototype>(primaryId.Prototype, out var primary))
            return;

        var name = primary.Recognizable ? primary.LocalizedName : primary.LocalizedPhysicalDescription;
        using (args.PushGroup(nameof(LiquidSplattersComponent)))
        {
            args.PushMarkup(Loc.GetString("liquid-splatters-examine",
                ("level", GetStainLevel(ent.Comp, solution)),
                ("color", solution.GetColor(_proto).ToHexNoAlpha()),
                ("reagent", name)));
        }
    }

    private static string GetStainLevel(LiquidSplattersComponent comp, Solution solution)
    {
        if (comp.MaxVolume <= 0)
            return "heavy";

        var fill = solution.Volume.Float() / comp.MaxVolume.Float();
        return fill switch
        {
            < 0.33f => "light",
            < 0.66f => "medium",
            _ => "heavy",
        };
    }
}
